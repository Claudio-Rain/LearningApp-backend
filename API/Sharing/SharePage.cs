using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Text.Json;
using Domain;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Sharing;

public static class SharedCardQuery
{
    /// <summary>The share, its card and the card's collection title; null when the token is unknown or the card is gone.</summary>
    public static async Task<(SharedItem Share, LearningItem Item, string? CollectionTitle)?> Find(AppDbContext context, string token)
    {
        var share = await context.SharedItems.AsNoTracking()
            .Where(s => s.Token == token)
            // The cover's bytes aren't needed here, only whether there is one.
            .Select(s => new SharedItem { Token = s.Token, LearningItemId = s.LearningItemId, CoverMimeType = s.CoverMimeType })
            .FirstOrDefaultAsync();
        if (share is null) return null;

        var item = await context.LearningItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == share.LearningItemId);
        if (item is null) return null;

        var collectionTitle = await context.Collections.AsNoTracking()
            .Where(c => c.Id == item.CollectionId)
            .Select(c => c.Title)
            .FirstOrDefaultAsync();
        return (share, item, collectionTitle);
    }

    /// <summary>A collection's cards in the app's order: by Position (unordered ones last), then title.</summary>
    public static IQueryable<LearningItem> Siblings(AppDbContext context, string collectionId) =>
        context.LearningItems.AsNoTracking()
            .Where(i => i.CollectionId == collectionId)
            .OrderBy(i => i.Position == null)
            .ThenBy(i => i.Position)
            .ThenBy(i => i.Title)
            .ThenBy(i => i.Id);
}

/// <summary>
/// /s/{token}: the web app's index.html, with the card's title, a short
/// description and the cover put in its head. Link previews (WhatsApp, X,
/// Telegram, iMessage...) read only that HTML and never run the app, so this is
/// the one place their preview can come from. The app then loads as usual and
/// shows the card (the /s/:token route).
/// </summary>
public static class SharePage
{
    private const int DescriptionLength = 180;

    public static void MapSharePage(this WebApplication app)
    {
        app.MapGet("/s/{token}", async (string token, HttpContext http, AppDbContext context, IWebHostEnvironment env) =>
        {
            var index = env.WebRootFileProvider.GetFileInfo("index.html");
            if (!index.Exists) return Results.NotFound();
            string html;
            using (var reader = new StreamReader(index.CreateReadStream())) html = await reader.ReadToEndAsync();

            http.Response.Headers.CacheControl = "no-cache";
            var shared = await SharedCardQuery.Find(context, token);
            // An unknown or revoked link still gets the app, which says so.
            if (shared is null) return Results.Content(WithHead(html, "Link not available", null, null, null, null), "text/html; charset=utf-8");

            var (share, item, collectionTitle) = shared.Value;
            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            var url = $"{origin}/s/{Uri.EscapeDataString(token)}";
            var image = share.CoverMimeType is null ? null : $"{origin}/api/public/shares/{Uri.EscapeDataString(token)}/cover.png";
            var description = Excerpt(item.Content);
            return Results.Content(WithHead(html, item.Title, description, collectionTitle, url, image), "text/html; charset=utf-8");
        });
    }

    private static string WithHead(string html, string title, string? description, string? siteName, string? url, string? image)
    {
        // Escapes what HTML needs (<, &, quotes) but keeps accents as they are.
        var e = HtmlEncoder.Create(UnicodeRanges.All);
        var tags = new StringBuilder();
        void Meta(string attr, string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) tags.Append($"\n    <meta {attr}=\"{key}\" content=\"{e.Encode(value)}\" />");
        }
        Meta("property", "og:type", "article");
        Meta("property", "og:title", title);
        Meta("property", "og:description", description);
        Meta("property", "og:site_name", siteName);
        Meta("property", "og:url", url);
        Meta("property", "og:image", image);
        Meta("name", "description", description);
        Meta("name", "twitter:card", image is null ? "summary" : "summary_large_image");
        // Shared pages are for people with the link, not for search engines.
        Meta("name", "robots", "noindex");

        var start = html.IndexOf("<title>", StringComparison.OrdinalIgnoreCase);
        var end = html.IndexOf("</title>", StringComparison.OrdinalIgnoreCase);
        if (start >= 0 && end > start)
            html = html[..start] + $"<title>{e.Encode(title)}</title>" + tags + html[(end + "</title>".Length)..];
        return html;
    }

    /// <summary>The start of the card's text, for the preview's description line.</summary>
    public static string? Excerpt(JsonDocument? content)
    {
        if (content is null) return null;
        var text = new StringBuilder();
        var blocks = content.RootElement.TryGetProperty("content", out var top) && top.ValueKind == JsonValueKind.Array
            ? top.EnumerateArray().ToList()
            : [];
        // Labels before the text ("فارسی", "English", a heading) say nothing in a preview.
        foreach (var block in blocks.SkipWhile(IsLabel)) Collect(block, text);
        var flat = string.Join(' ', text.ToString().Split((char[])[' ', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries));
        if (flat.Length == 0) return null;
        if (flat.Length <= DescriptionLength) return flat;
        var cut = flat.LastIndexOf(' ', DescriptionLength);
        return flat[..(cut > DescriptionLength / 2 ? cut : DescriptionLength)] + "…";
    }

    // A heading, or a short paragraph that is all bold (a section label).
    private static bool IsLabel(JsonElement block)
    {
        var type = block.TryGetProperty("type", out var t) ? t.GetString() : null;
        if (type == "heading") return true;
        if (type != "paragraph" || !block.TryGetProperty("content", out var parts) || parts.ValueKind != JsonValueKind.Array) return false;
        var texts = parts.EnumerateArray().ToList();
        if (texts.Count == 0) return true;
        var allBold = texts.All(p =>
            p.TryGetProperty("marks", out var marks) && marks.ValueKind == JsonValueKind.Array
            && marks.EnumerateArray().Any(m => m.TryGetProperty("type", out var mt) && mt.GetString() == "bold"));
        var words = string.Concat(texts.Select(p => p.TryGetProperty("text", out var x) ? x.GetString() : ""))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return allBold && words <= 4;
    }

    // Tiptap JSON: text lives in "text" nodes; blocks are separated by a space.
    private static void Collect(JsonElement node, StringBuilder text)
    {
        if (node.ValueKind != JsonValueKind.Object) return;
        if (node.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String) text.Append(t.GetString());
        if (node.TryGetProperty("content", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray()) Collect(child, text);
            text.Append(' ');
        }
    }
}
