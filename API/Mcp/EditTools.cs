using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Domain;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using Persistence;

namespace API.Mcp;

// Writing tools: edit, create, exclude, and the progress report. Every write
// sets lastModified to now, so the app's next sync takes the server's copy.
public sealed partial class StudyTools
{
    public record CardDraft(
        [property: Description("The front: a question ending in \"?\". Markdown; a numbered list here shows as multiple-choice options.")]
        [property: JsonPropertyName("question")] string Question,
        [property: Description("The back, in Markdown: **bold**, lists, tables, $inline$ and $$display$$ LaTeX, ```mermaid diagrams.")]
        [property: JsonPropertyName("answer")] string Answer);

    [McpServerTool(Name = "edit_card", Destructive = true, Idempotent = true, Title = "Edit a card")]
    [Description("""
        Rewrites a card's question, answer, or both, in Markdown. Only when the user asks for it.
        Call get_writing_guide first (once per conversation), then get_answer, and edit what it returned:
        the answer is replaced as a whole, so send the full new answer, not a diff.
        Plots are ```plot blocks you can edit. Lines like "[picture #2: …]", "[audio clip #3: …]" or "[drawing pad #4: …]"
        stand for parts made in the app: keep such a line to keep that part, delete it to remove it.
        Colors and highlights in the old answer are not kept.
        """)]
    public static async Task<string> EditCard(
        AppDbContext db,
        [Description("The card id.")] string cardId,
        [Description("The new question (Markdown). Leave out to keep it.")] string? question = null,
        [Description("The new full answer (Markdown). Leave out to keep it.")] string? answer = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(question) && string.IsNullOrWhiteSpace(answer)) return "Nothing to change: give a question, an answer, or both.";
        var item = await db.LearningItems.FirstOrDefaultAsync(i => i.Id == cardId, ct);
        if (item is null) return $"No card with id {cardId}.";

        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(question))
        {
            (item.Title, item.TitleContent) = CardMarkdown.TitleFields(question);
            notes.Add("question updated");
        }
        if (!string.IsNullOrWhiteSpace(answer))
        {
            CardText.ToMarkdown(item.Content, out var widgets);
            item.Content = CardMarkdown.ToDoc(answer, widgets);
            // The share picture's summary was cut from the old answer.
            item.ShareSummary = null;
            CardText.ToMarkdown(item.Content, out var after);
            notes.Add("answer updated");
            if (widgets.Count > after.Count) notes.Add($"{widgets.Count - after.Count} app-only part(s) removed");
        }
        item.LastModified = Now();
        await db.SaveChangesAsync(ct);
        return $"Saved card {cardId}: {string.Join(", ", notes)}. The app shows it after its next sync.";
    }

    [McpServerTool(Name = "create_cards", Destructive = false, Title = "Create cards")]
    [Description("""
        Adds new cards to a collection (get its id from list_collections). Only when the user asks for new cards.
        Call get_writing_guide first (once per conversation) and follow it: it holds the user's rules for questions and
        answers, and the Markdown the app understands (formulas, callouts, ```plot interactive plots, ```mermaid diagrams).
        A question already in that collection is skipped.
        """)]
    public static async Task<string> CreateCards(
        AppDbContext db,
        [Description("The collection id to add the cards to.")] string collectionId,
        [Description("The cards to add (1-30).")] CardDraft[] cards,
        CancellationToken ct = default)
    {
        var collection = await db.Collections.FirstOrDefaultAsync(c => c.Id == collectionId, ct);
        if (collection is null) return $"No collection with id {collectionId}.";
        if (cards is not { Length: > 0 }) return "No cards given.";
        if (cards.Length > 30) return "At most 30 cards per call.";

        var existing = (await db.LearningItems.Where(i => i.CollectionId == collectionId).Select(i => i.Title).ToListAsync(ct))
            .Select(Normalize).ToHashSet();
        var now = Now();
        var sb = new StringBuilder();
        var added = 0;
        foreach (var draft in cards)
        {
            if (string.IsNullOrWhiteSpace(draft.Question)) continue;
            var (title, titleContent) = CardMarkdown.TitleFields(draft.Question);
            if (!existing.Add(Normalize(title)))
            {
                sb.Append($"- skipped (already there): {title}\n");
                continue;
            }
            var item = new LearningItem
            {
                Id = Guid.NewGuid().ToString(),
                CollectionId = collectionId,
                Title = title,
                TitleContent = titleContent,
                Content = CardMarkdown.ToDoc(draft.Answer ?? ""),
                DateCreated = now,
                LastModified = now,
            };
            db.LearningItems.Add(item);
            added++;
            sb.Append($"- card {item.Id}: {title}\n");
        }
        collection.NumberOfItems += added;
        collection.LastModified = now;
        await db.SaveChangesAsync(ct);
        return $"Added {added} card(s) to {collection.Title}:\n{sb}";
    }

    [McpServerTool(Name = "set_card_excluded", Destructive = false, Idempotent = true, Title = "Hide or bring back a card")]
    [Description("Hides a card from practice (excluded = true), like the app's exclude button, or brings it back (excluded = false). The card itself is never deleted.")]
    public static async Task<string> SetCardExcluded(
        AppDbContext db,
        [Description("The card id.")] string cardId,
        [Description("true to hide it from practice, false to bring it back.")] bool excluded = true,
        CancellationToken ct = default)
    {
        var item = await db.LearningItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == cardId, ct);
        if (item is null) return $"No card with id {cardId}.";
        var rows = await db.ExcludedItems.Where(e => e.LearningItemId == cardId).ToListAsync(ct);

        if (excluded)
        {
            if (rows.Count > 0) return $"Already hidden: {item.Title}";
            var now = Now();
            db.ExcludedItems.Add(new ExcludedItem { Id = Guid.NewGuid().ToString(), LearningItemId = cardId, DateCreated = now, LastModified = now });
            await db.SaveChangesAsync(ct);
            return $"Hidden from practice: {item.Title}";
        }

        if (rows.Count == 0) return $"It wasn't hidden: {item.Title}";
        db.ExcludedItems.RemoveRange(rows);
        await db.SaveChangesAsync(ct);
        return $"Back in practice: {item.Title}";
    }

    [McpServerTool(Name = "get_progress", ReadOnly = true, Title = "Study progress")]
    [Description("How the user's practice is going: cards answered per day with the share right, the current mix of new/weak/fair/good/mastered cards, the day streak, and the weakest practiced cards.")]
    public static async Task<string> GetProgress(
        AppDbContext db,
        [Description("Collection id(s), sub-collections included: one id, a list, or ids separated by commas. Leave empty for everything.")] JsonElement? collectionIds = null,
        [Description("Same as collectionIds, for a single id.")] string? collectionId = null,
        [Description("How many days back to show (1-60).")] int days = 7,
        CancellationToken ct = default)
    {
        days = Math.Clamp(days, 1, 60);
        var excluded = await ExcludedIds(db, ct);
        var itemsQuery = db.LearningItems.AsNoTracking();
        if (Ids(collectionIds, collectionId) is { } wanted)
        {
            var scope = await WithDescendants(db, wanted, ct);
            itemsQuery = itemsQuery.Where(i => scope.Contains(i.CollectionId));
        }
        var items = await itemsQuery.Select(i => new { i.Id, i.Title }).ToListAsync(ct);
        var ids = items.Where(i => !excluded.Contains(i.Id)).Select(i => i.Id).ToHashSet();
        var progress = await ProgressMap(db, ct);
        var logs = await db.AttemptLogs.AsNoTracking().ToListAsync(ct);
        logs = [.. logs.Where(l => ids.Contains(l.LearningItemId))];

        // Days are the user's days: the app writes local times with an offset
        // ("...-03:00"); take it from the newest such log.
        var offset = logs.Select(l => DateTimeOffset.TryParse(l.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTimeOffset?)null)
            .Where(d => d is not null)
            .OrderByDescending(d => d)
            .FirstOrDefault(d => d!.Value.Offset != TimeSpan.Zero)?.Offset ?? TimeSpan.Zero;

        var byDay = logs
            .Select(l => DateTimeOffset.TryParse(l.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? (Day: DateOnly.FromDateTime(d.ToOffset(offset).DateTime), l.IsCorrect) : default)
            .Where(x => x.Day != default)
            .GroupBy(x => x.Day)
            .ToDictionary(g => g.Key, g => (Total: g.Count(), Right: g.Count(x => x.IsCorrect)));

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(offset).DateTime);
        var streak = 0;
        for (var d = byDay.ContainsKey(today) ? today : today.AddDays(-1); byDay.ContainsKey(d); d = d.AddDays(-1)) streak++;

        var sb = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{ids.Count} cards in scope. Streak: {streak} day(s).\n\n"));
        sb.Append($"Last {days} days (answered, % right):\n");
        for (var d = today.AddDays(-(days - 1)); d <= today; d = d.AddDays(1))
        {
            var (total, right) = byDay.GetValueOrDefault(d);
            sb.Append($"- {d.ToString("ddd yyyy-MM-dd", CultureInfo.InvariantCulture)}: {total}{(total > 0 ? $", {100 * right / total}%" : "")}\n");
        }

        var tiers = ids.Select(id => Tier(progress.GetValueOrDefault(id))).ToList();
        sb.Append("\nNow: ").Append(string.Join(", ", TierNames.Select(t => $"{tiers.Count(x => x == t)} {t}"))).Append('\n');

        var titles = items.ToDictionary(i => i.Id, i => i.Title);
        var weakest = ids.Select(id => (Id: id, P: progress.GetValueOrDefault(id)))
            .Where(x => !IsNew(x.P))
            .OrderBy(x => x.P!.StrengthScore).ThenByDescending(x => x.P!.TotalAttempts)
            .Take(5).ToList();
        if (weakest.Count > 0)
        {
            sb.Append("\nWeakest practiced cards:\n");
            foreach (var (id, p) in weakest) sb.Append($"- card {id} ({Describe(p)}): {titles[id]}\n");
        }
        return sb.ToString();
    }

    private static readonly Lazy<string> Guide = new(() =>
    {
        using var stream = typeof(StudyTools).Assembly.GetManifestResourceStream("WritingGuide.md")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    [McpServerTool(Name = "get_writing_guide", ReadOnly = true, Title = "How to write cards")]
    [Description("The user's rules for writing cards (questions, answers, per-domain style, Persian) and the Markdown the app understands, including ```plot interactive plots. Read it before create_cards or edit_card.")]
    public static string GetWritingGuide() => Guide.Value;

    private static string Now() => DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Normalize(string title) => string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}
