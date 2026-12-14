using System.ComponentModel;
using System.Globalization;
using System.Text;
using Domain;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using Persistence;

namespace API.Mcp;

/// <summary>
/// Practice the app's cards from any MCP chat client (Claude, ChatGPT, ...).
/// Ratings move a card's strength exactly like the app's study screen does
/// (src/views/study/composables/useStudySession.ts), and the app picks them up
/// on its next sync, since the newer last_reviewed_at wins.
/// </summary>
[McpServerToolType]
public sealed partial class StudyTools
{
    public const string Instructions = """
        This is the user's personal flashcard app. Use it to quiz the user.

        Practice loop:
        1. If the user didn't say what to study, call list_collections and let them pick (or use search_cards for a topic).
        2. Call next_cards for that collection. It returns questions only, weakest first.
        3. Ask ONE question at a time, exactly as written. Do not reveal or hint at the answer.
        4. After the user answers, call get_answer and compare their answer to the card.
        5. Call record_answer with an honest rating (very_hard = wrong or blank, hard = partly right, good = right, easy = instant and complete).
           The user may ask to change it (call record_answer again only if they say so; it counts as another attempt).
        6. Reply in this shape, then stop and wait:
           - The answer in one or two short lines (for a word: the word, how it sounds, one tiny example). No lectures, no extra tips.
           - The rating in a few words, e.g. "✓ good" or "✗ very hard".
           - The next question right away.
           Fetch more with next_cards when you run out. Explain more only when the user asks.

        Changing cards: when the user asks, fix or improve a card with edit_card (call get_answer first), add new ones with create_cards.
        Before writing any card, call get_writing_guide once and follow it. Hide a card from practice with set_card_excluded. Confirm in one line what changed. get_progress answers "how am I doing?".

        Talk to the user in the language they write in, even when the cards are in another language.
        Formulas are LaTeX between $ signs; ```plot blocks are the app's interactive plots; bracketed notes like [picture #1: …] describe parts only the app can show.
        """;

    private static readonly Dictionary<string, double> Ease = new()
    {
        ["very_hard"] = -0.15,
        ["hard"] = -0.1,
        ["good"] = 0.1,
        ["easy"] = 0.15,
        ["reset"] = -1,
        ["learned"] = 1,
    };

    [McpServerTool(Name = "list_collections", ReadOnly = true, Title = "List collections")]
    [Description("Lists every card collection as a tree, with its id, how many cards it has, and how many are new / weak / fair / good / mastered.")]
    public static async Task<string> ListCollections(AppDbContext db, CancellationToken ct)
    {
        var collections = await db.Collections.AsNoTracking().ToListAsync(ct);
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Title, ct);
        var excluded = await ExcludedIds(db, ct);
        var items = await db.LearningItems.AsNoTracking()
            .Select(i => new { i.Id, i.CollectionId }).ToListAsync(ct);
        var progress = await ProgressMap(db, ct);

        var tiersByCollection = items.Where(i => !excluded.Contains(i.Id))
            .GroupBy(i => i.CollectionId)
            .ToDictionary(g => g.Key, g => g.Select(i => Tier(progress.GetValueOrDefault(i.Id))).ToList());

        var children = collections.ToLookup(c => c.ParentId ?? "");
        var sb = new StringBuilder("Collections (id | title | cards incl. sub-collections: new/weak/fair/good/mastered)\n");

        // A collection's cards plus all its sub-collections', as next_cards draws them.
        List<string> Subtree(string id, HashSet<string> seen) =>
            !seen.Add(id) ? [] : [.. tiersByCollection.GetValueOrDefault(id) ?? [], .. children[id].SelectMany(ch => Subtree(ch.Id, seen))];

        void Write(Collection c, int depth)
        {
            var tiers = Subtree(c.Id, []);
            var counts = string.Join("/", TierNames.Select(t => tiers.Count(x => x == t)));
            var category = c.CategoryId is not null && categories.TryGetValue(c.CategoryId, out var cat) ? $" [{cat}]" : "";
            sb.Append(new string(' ', depth * 2)).Append($"- {c.Id} | {c.Title}{category}{(c.Starred == true ? " ★" : "")} | {tiers.Count} cards: {counts}\n");
            foreach (var child in Ordered(children[c.Id])) Write(child, depth + 1);
        }

        var ids = collections.Select(c => c.Id).ToHashSet();
        // Top level, plus any whose parent is gone, so nothing is hidden.
        foreach (var root in Ordered(collections.Where(c => c.ParentId is null || !ids.Contains(c.ParentId)))) Write(root, 0);
        return sb.ToString();
    }

    [McpServerTool(Name = "next_cards", ReadOnly = true, Title = "Next cards to practice")]
    [Description("The next cards to practice from the given collections (and their sub-collections), in the app's study order: never-practiced first, then weakest, then least recently reviewed. Returns card ids and questions only, never answers.")]
    public static async Task<string> NextCards(
        AppDbContext db,
        [Description("Collection ids from list_collections. Leave empty to draw from every collection.")] string[]? collectionIds = null,
        [Description("How many cards to return (1-30).")] int count = 5,
        [Description("Card ids already asked in this conversation, to skip.")] string[]? skipCardIds = null,
        CancellationToken ct = default)
    {
        var excluded = await ExcludedIds(db, ct);
        var query = db.LearningItems.AsNoTracking();
        if (collectionIds is { Length: > 0 })
        {
            var scope = await WithDescendants(db, collectionIds, ct);
            query = query.Where(i => scope.Contains(i.CollectionId));
        }
        var items = await query.ToListAsync(ct);
        var progress = await ProgressMap(db, ct);
        var skip = skipCardIds?.ToHashSet() ?? [];

        var queue = items
            .Where(i => !excluded.Contains(i.Id) && !skip.Contains(i.Id))
            .Select(i => (Item: i, Progress: progress.GetValueOrDefault(i.Id)))
            .OrderBy(x => IsNew(x.Progress) ? 0 : 1)
            .ThenBy(x => x.Progress?.StrengthScore ?? 0)
            .ThenBy(x => x.Progress?.LastReviewedAt is { } r && DateTimeOffset.TryParse(r, out var d) ? d : DateTimeOffset.MaxValue)
            .ThenBy(x => x.Item.Position ?? double.MaxValue)
            .ThenBy(x => x.Item.Title, StringComparer.CurrentCulture)
            .Take(Math.Clamp(count, 1, 30))
            .ToList();

        if (queue.Count == 0) return "No cards to practice there.";
        var collectionTitles = await db.Collections.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Title, ct);

        var sb = new StringBuilder($"{queue.Count} cards (ask one at a time; call get_answer after the user replies):\n\n");
        foreach (var (item, p) in queue)
        {
            sb.Append($"### card {item.Id}\n")
              .Append($"collection: {collectionTitles.GetValueOrDefault(item.CollectionId, "?")} · strength: {Describe(p)}\n")
              .Append(Question(item)).Append("\n\n");
        }
        return sb.ToString();
    }

    [McpServerTool(Name = "get_answer", ReadOnly = true, Title = "Show a card's answer")]
    [Description("A card's question and full answer, to check what the user replied. Call it only after the user has answered.")]
    public static async Task<string> GetAnswer(
        AppDbContext db,
        [Description("The card id.")] string cardId,
        CancellationToken ct = default)
    {
        var item = await db.LearningItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == cardId, ct);
        if (item is null) return $"No card with id {cardId}.";
        var p = await db.CardProgress.AsNoTracking().FirstOrDefaultAsync(x => x.LearningItemId == cardId, ct);
        var answer = CardText.ToMarkdown(item.Content);
        return $"""
            card {item.Id} · strength: {Describe(p)}

            QUESTION:
            {Question(item)}

            ANSWER:
            {(answer.Length > 0 ? answer : "(this card has no answer written)")}
            """;
    }

    [McpServerTool(Name = "record_answer", Destructive = false, Idempotent = false, Title = "Rate an answer")]
    [Description("Saves how the user did on a card, moving its strength like the app's rating buttons: very_hard -0.15, hard -0.1, good +0.1, easy +0.15 (strength stays within 0-1). reset sets it to 0 and learned to 1: use those only when the user asks.")]
    public static async Task<string> RecordAnswer(
        AppDbContext db,
        [Description("The card id.")] string cardId,
        [Description("One of: very_hard, hard, good, easy, reset, learned.")] string rating,
        CancellationToken ct = default)
    {
        if (!Ease.TryGetValue(rating.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_'), out var ease))
            return $"Unknown rating '{rating}'. Use one of: {string.Join(", ", Ease.Keys)}.";
        if (!await db.LearningItems.AnyAsync(i => i.Id == cardId, ct)) return $"No card with id {cardId}.";

        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        db.AttemptLogs.Add(new AttemptLog
        {
            Id = Guid.NewGuid().ToString(),
            LearningItemId = cardId,
            EaseScore = ease,
            IsCorrect = ease > 0,
            CreatedAt = now,
        });

        var p = await db.CardProgress.Where(x => x.LearningItemId == cardId)
            .OrderByDescending(x => x.LastReviewedAt).FirstOrDefaultAsync(ct);
        var before = p?.StrengthScore;
        if (p is null)
        {
            p = new CardProgress
            {
                Id = Guid.NewGuid().ToString(),
                LearningItemId = cardId,
                StrengthScore = Math.Max(0, ease),
                LastReviewedAt = now,
                TotalAttempts = 1,
                WeightedAttempts = ease,
            };
            db.CardProgress.Add(p);
        }
        else
        {
            p.StrengthScore = Math.Clamp(p.StrengthScore + ease, 0, 1);
            p.LastReviewedAt = now;
            p.TotalAttempts++;
            p.WeightedAttempts += ease;
        }
        await db.SaveChangesAsync(ct);

        return string.Create(CultureInfo.InvariantCulture,
            $"Saved: {rating}. Strength {(before is { } b ? b.ToString("0.00", CultureInfo.InvariantCulture) : "new")} → {p.StrengthScore:0.00} ({Tier(p)}), {p.TotalAttempts} attempts.");
    }

    [McpServerTool(Name = "search_cards", ReadOnly = true, Title = "Search cards")]
    [Description("Finds cards whose question contains the given text (case-insensitive). Returns ids and questions, not answers.")]
    public static async Task<string> SearchCards(
        AppDbContext db,
        [Description("Text to look for in the questions.")] string query,
        [Description("Maximum results (1-30).")] int limit = 10,
        CancellationToken ct = default)
    {
        var pattern = $"%{query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
        var items = await db.LearningItems.AsNoTracking()
            .Where(i => EF.Functions.ILike(i.Title, pattern))
            .OrderBy(i => i.Title.Length)
            .Take(Math.Clamp(limit, 1, 30))
            .ToListAsync(ct);
        if (items.Count == 0) return $"No card mentions \"{query}\".";

        var ids = items.Select(i => i.Id).ToList();
        var progress = await db.CardProgress.AsNoTracking().Where(p => ids.Contains(p.LearningItemId))
            .ToDictionaryAsync(p => p.LearningItemId, ct);
        var collectionTitles = await db.Collections.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Title, ct);

        var sb = new StringBuilder();
        foreach (var i in items)
            sb.Append($"- card {i.Id} ({collectionTitles.GetValueOrDefault(i.CollectionId, "?")}, {Describe(progress.GetValueOrDefault(i.Id))}): {i.Title}\n");
        return sb.ToString();
    }

    // ---- helpers ----

    private static readonly string[] TierNames = ["new", "weak", "fair", "good", "mastered"];

    // Same bands as the frontend's src/utils/strength.ts.
    private static string Tier(CardProgress? p) =>
        IsNew(p) ? "new" : p!.StrengthScore switch { < 0.25 => "weak", < 0.5 => "fair", < 0.75 => "good", _ => "mastered" };

    private static bool IsNew(CardProgress? p) => p is null || p.TotalAttempts == 0;

    private static string Describe(CardProgress? p) =>
        IsNew(p) ? "new (never practiced)" : string.Create(CultureInfo.InvariantCulture, $"{Tier(p)} {p!.StrengthScore:0.00}, {p.TotalAttempts} attempts");

    // The rich title holds what the front shows (options, formulas); the plain
    // title is the fallback.
    private static string Question(LearningItem item) =>
        CardText.ToMarkdown(item.TitleContent) is { Length: > 0 } rich ? rich : item.Title;

    private static async Task<HashSet<string>> ExcludedIds(AppDbContext db, CancellationToken ct) =>
        (await db.ExcludedItems.AsNoTracking().Select(e => e.LearningItemId).ToListAsync(ct)).ToHashSet();

    private static async Task<Dictionary<string, CardProgress>> ProgressMap(AppDbContext db, CancellationToken ct) =>
        (await db.CardProgress.AsNoTracking().ToListAsync(ct))
            .GroupBy(p => p.LearningItemId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.LastReviewedAt, StringComparer.Ordinal).First());

    private static async Task<List<string>> WithDescendants(AppDbContext db, string[] roots, CancellationToken ct)
    {
        var all = await db.Collections.AsNoTracking().Select(c => new { c.Id, c.ParentId }).ToListAsync(ct);
        var children = all.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!, c => c.Id);
        var result = new HashSet<string>();
        var stack = new Stack<string>(roots);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!result.Add(id)) continue;
            foreach (var child in children[id]) stack.Push(child);
        }
        return [.. result];
    }

    private static IEnumerable<Collection> Ordered(IEnumerable<Collection> cs) =>
        cs.OrderBy(c => c.Order ?? double.MaxValue).ThenBy(c => c.Title, StringComparer.CurrentCulture);
}
