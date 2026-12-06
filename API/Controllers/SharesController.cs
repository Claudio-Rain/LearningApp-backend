using System.Security.Cryptography;
using System.Text.Json;
using API.Sharing;
using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

/// <summary>
/// Public links to single cards. Making, reading and revoking a card's link
/// goes through the API key like everything else; reading a shared card by its
/// token is under /api/public, which ApiKeyMiddleware lets through, and returns
/// that card and, read-only, the other cards of its collection.
/// </summary>
[ApiController]
public class SharesController(AppDbContext context) : ControllerBase
{
    // A cover is one small PNG/JPEG preview; 2 MB is far more than one needs.
    private const int MaxCoverBytes = 2 * 1024 * 1024;

    public record ShareInfo(string Token);

    // The card's current link, or 404 when it isn't shared.
    [HttpGet("api/learningitems/{id}/share")]
    public async Task<ActionResult<ShareInfo>> GetShare(string id)
    {
        var share = await context.SharedItems.AsNoTracking().FirstOrDefaultAsync(s => s.LearningItemId == id);
        return share is null ? NotFound() : new ShareInfo(share.Token);
    }

    /// <param name="Cover">The preview picture as base64 (no data: prefix); null keeps none.</param>
    public record ShareRequest(string? Cover, string? CoverType);

    // Share the card: makes its link, or keeps the one it has and replaces the
    // cover (the card may have changed since it was first shared).
    [HttpPut("api/learningitems/{id}/share")]
    public async Task<ActionResult<ShareInfo>> Share(string id, ShareRequest request)
    {
        if (!await context.LearningItems.AnyAsync(i => i.Id == id)) return NotFound();

        byte[]? cover = null;
        if (request.Cover is { Length: > 0 })
        {
            try { cover = Convert.FromBase64String(request.Cover); }
            catch (FormatException) { return BadRequest("Cover is not valid base64"); }
            if (cover.Length > MaxCoverBytes) return BadRequest("Cover is too large");
            if (ImageKind(cover) is not { } kind || kind != request.CoverType) return BadRequest("Cover must be a PNG or JPEG");
        }

        var share = await context.SharedItems.FirstOrDefaultAsync(s => s.LearningItemId == id);
        if (share is null)
        {
            share = new SharedItem { Token = NewToken(), LearningItemId = id };
            context.SharedItems.Add(share);
        }
        share.CoverImage = cover;
        share.CoverMimeType = cover is null ? null : request.CoverType;

        await context.SaveChangesAsync();
        return new ShareInfo(share.Token);
    }

    // Revoke: the old link stops working at once. Sharing again makes a new one.
    [HttpDelete("api/learningitems/{id}/share")]
    public async Task<IActionResult> Unshare(string id)
    {
        await context.SharedItems.Where(s => s.LearningItemId == id).ExecuteDeleteAsync();
        return NoContent();
    }

    public record SharedCard(string Title, JsonDocument? TitleContent, JsonDocument? Content, string? CollectionTitle, bool HasCover);

    // What a visitor sees. Public: no API key.
    [HttpGet("api/public/shares/{token}")]
    public async Task<ActionResult<SharedCard>> GetSharedCard(string token)
    {
        var shared = await SharedCardQuery.Find(context, token);
        if (shared is null) return NotFound();
        var (share, item, collectionTitle) = shared.Value;
        // A visitor may keep the page open; let it be cached briefly, not forever,
        // so an edit or a revoke shows up soon.
        Response.Headers.CacheControl = "public, max-age=60";
        return new SharedCard(item.Title, item.TitleContent, item.Content, collectionTitle, share.CoverMimeType is not null);
    }

    public record SharedEntry(string Title, JsonDocument? TitleContent);
    public record SharedCollection(string? Title, int Start, List<SharedEntry> Items);

    // The shared card's collection, titles only, in the collection's order;
    // Start is where the shared card sits. A link to one card lets its reader
    // go through the rest of that collection. Public: no API key.
    [HttpGet("api/public/shares/{token}/collection")]
    public async Task<ActionResult<SharedCollection>> GetSharedCollection(string token)
    {
        var shared = await SharedCardQuery.Find(context, token);
        if (shared is null) return NotFound();
        var (_, item, collectionTitle) = shared.Value;
        var items = await SharedCardQuery.Siblings(context, item.CollectionId)
            .Select(i => new { i.Id, i.Title, i.TitleContent })
            .ToListAsync();
        Response.Headers.CacheControl = "public, max-age=60";
        return new SharedCollection(
            collectionTitle,
            Math.Max(0, items.FindIndex(i => i.Id == item.Id)),
            items.Select(i => new SharedEntry(i.Title, i.TitleContent)).ToList());
    }

    // One card of the shared card's collection, by its place in that order.
    [HttpGet("api/public/shares/{token}/collection/{index:int}")]
    public async Task<ActionResult<SharedCard>> GetSharedSibling(string token, int index)
    {
        if (index < 0) return NotFound();
        var shared = await SharedCardQuery.Find(context, token);
        if (shared is null) return NotFound();
        var (_, item, collectionTitle) = shared.Value;
        var sibling = await SharedCardQuery.Siblings(context, item.CollectionId).Skip(index).FirstOrDefaultAsync();
        if (sibling is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=60";
        return new SharedCard(sibling.Title, sibling.TitleContent, sibling.Content, collectionTitle, false);
    }

    // The preview picture. Public: link previews fetch it without any key. The
    // name ends in .png because some previewers go by the extension (a JPEG
    // cover still says image/jpeg in its Content-Type).
    [HttpGet("api/public/shares/{token}/cover.png")]
    [HttpHead("api/public/shares/{token}/cover.png")]
    public async Task<IActionResult> GetCover(string token)
    {
        var cover = await context.SharedItems.AsNoTracking()
            .Where(s => s.Token == token && s.CoverImage != null)
            .Select(s => new { s.CoverImage, s.CoverMimeType })
            .FirstOrDefaultAsync();
        if (cover is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=300";
        return File(cover.CoverImage!, cover.CoverMimeType!);
    }

    // 15 random bytes = 20 URL-safe characters (120 bits): unguessable, still short.
    private static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(15)).Replace('+', '-').Replace('/', '_');

    // Checked by content, not by what the client claims.
    private static string? ImageKind(byte[] bytes) =>
        bytes.AsSpan().StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47]) ? "image/png"
        : bytes.AsSpan().StartsWith((byte[])[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : null;
}
