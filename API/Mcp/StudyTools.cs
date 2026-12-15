using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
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
        This is the user's personal flashcard app. Quiz them with THEIR cards only.

        Practice is a loop, and every tool result tells you the next step:
        1. Pick what to study: the collection the user named, or list_collections (search_cards for a topic) and let them choose.
        2. Call next_question with that collection's id and ask the user the question it returns.
        3. When the user replies (even "I don't know"), call check_answer with the card id and their reply.
           Judge ONLY against the card's answer it returns, never from your own knowledge.
        4. Call record_answer with a rating. Its result holds the next question: ask it right away.

        Rules:
        - Never ask a question that didn't come from next_question or record_answer, and never invent or repeat cards.
        - Record every answered card, blanks included (very_hard). Change a rating only if the user asks (it counts as another attempt),
          or if they finish the same answer right after you rated it and before answering the next question.
        - Voice often splits one reply into pieces. A fragment or hesitation ("mm", "it ends in T", "let me think") is not an answer:
          don't check or rate it; wait, or ask for the full word in a few words.
        - If a new message is just another piece of an answer you already rated (an extra example, "y así"), reply with only a short
          remark on it ("¡Sí, delâ!") and stop: don't repeat the next question, the card's answer or a round summary.
        - Praise only what matches the card's answer. If the reply is unclear or doesn't match, say so plainly.
        - Keep replies short: the right answer in 1-2 lines (for a word: the word, how it sounds, one tiny example),
          the rating ("✓ good" / "✗ very hard"), then the next question. Explain more only when asked.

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

        // A collection's cards plus all its sub-collections', as next_question draws them.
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

    // A card asked this recently waits until the rest of the round is done.
    private static readonly TimeSpan RoundWindow = TimeSpan.FromMinutes(15);

    [McpServerTool(Name = "next_question", ReadOnly = true, Title = "Next question")]
    [Description("Starts or continues practice: the next card to ask from the given collections (sub-collections included), in the app's study order (never-practiced first, then weakest). Returns one question, never its answer.")]
    public static async Task<string> NextQuestion(
        AppDbContext db,
        [Description("Collection id(s) from list_collections: one id, a list, or ids separated by commas. Leave empty to draw from every collection.")] JsonElement? collectionIds = null,
        [Description("Same as collectionIds, for a single id.")] string? collectionId = null,
        CancellationToken ct = default) =>
        await NextQuestionText(db, Ids(collectionIds, collectionId), null, true, ct);

    // The old name of next_question. ChatGPT keeps the tool list it saw when
    // the connector was added, so it still calls this one after the rename.
    [McpServerTool(Name = "next_cards", ReadOnly = true, Title = "Next question (old name)")]
    [Description("Same as next_question: the next card to ask. Returns one question, never its answer.")]
    public static async Task<string> NextCards(
        AppDbContext db,
        [Description("Collection id(s) from list_collections: one id, a list, or ids separated by commas.")] JsonElement? collectionIds = null,
        [Description("Same as collectionIds, for a single id.")] string? collectionId = null,
        [Description("Ignored; kept for old clients.")] JsonElement? count = null,
        [Description("Ignored; kept for old clients.")] JsonElement? skipCardIds = null,
        CancellationToken ct = default) =>
        await NextQuestionText(db, Ids(collectionIds, collectionId), null, true, ct);

    [McpServerTool(Name = "check_answer", ReadOnly = true, Title = "Check an answer")]
    [Description("Call right after the user replies to a practice question: returns the card's own answer to judge their reply against. Nothing is saved yet.")]
    public static async Task<string> CheckAnswer(
        AppDbContext db,
        [Description("The card id from the question.")] string cardId,
        [Description("What the user replied, word for word (\"I don't know\" too).")] string userAnswer,
        CancellationToken ct = default)
    {
        var item = await db.LearningItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == cardId, ct);
        if (item is null) return $"No card with id {cardId}. Call next_question to get a real card.";
        var answer = CardText.ToMarkdown(item.Content);
        return $"""
            The user answered: "{userAnswer}"

            THE CARD'S ANSWER (judge only against this, not your own knowledge):
            {(answer.Length > 0 ? answer : item.Title + "\n(this card has no answer written)")}

            → Tell the user in 1-2 lines whether they got it, and the right answer.
            → Then call record_answer with cardId "{item.Id}" and a rating: very_hard = wrong or blank, hard = partly right, good = right, easy = instant and complete.
              Its result holds the next question.
            """;
    }

    [McpServerTool(Name = "get_answer", ReadOnly = true, Title = "Read a card")]
    [Description("A card's question and full answer, outside practice: to edit it, or when the user asks to see a card. During practice use check_answer instead.")]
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
    [Description("Saves how the user did on a card (after check_answer) and returns the next question. Ratings move the card's strength like the app's buttons: very_hard -0.15, hard -0.1, good +0.1, easy +0.15. reset (to 0) and learned (to 1) only when the user asks.")]
    public static async Task<string> RecordAnswer(
        AppDbContext db,
        [Description("The card id.")] string cardId,
        [Description("One of: very_hard, hard, good, easy, reset, learned.")] string rating,
        [Description("The collection id(s) being practiced, as given to next_question. Leave empty to continue in this card's collection.")] JsonElement? collectionIds = null,
        [Description("Same as collectionIds, for a single id.")] string? collectionId = null,
        CancellationToken ct = default)
    {
        if (!Ease.TryGetValue(rating.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_'), out var ease))
            return $"Unknown rating '{rating}'. Use one of: {string.Join(", ", Ease.Keys)}.";
        var card = await db.LearningItems.AsNoTracking().Where(i => i.Id == cardId).Select(i => new { i.CollectionId }).FirstOrDefaultAsync(ct);
        if (card is null) return $"No card with id {cardId}.";

        var now = Now();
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
        // Was this card still due this round? Then answering it may finish the round.
        var wasFresh = p?.LastReviewedAt is not { } last
            || !DateTimeOffset.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.None, out var lastAt)
            || lastAt <= DateTimeOffset.UtcNow - RoundWindow;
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

        var saved = string.Create(CultureInfo.InvariantCulture,
            $"Saved: {rating}. Strength {(before is { } b ? b.ToString("0.00", CultureInfo.InvariantCulture) : "new")} → {p.StrengthScore:0.00} ({Tier(p)}).");
        var scope = Ids(collectionIds, collectionId) ?? [card.CollectionId];
        return saved + "\n\n" + await NextQuestionText(db, scope, cardId, wasFresh, ct);
    }

    /// <summary>
    /// The next card as instructions a chat model can't misread: the question,
    /// its id, how many are left this round, and what to call next. Cards asked
    /// in the last 15 minutes wait until every other one has had its turn.
    /// </summary>
    private static async Task<string> NextQuestionText(AppDbContext db, string[]? collectionIds, string? justAsked, bool announceRound, CancellationToken ct)
    {
        var excluded = await ExcludedIds(db, ct);
        var query = db.LearningItems.AsNoTracking();
        if (collectionIds is { Length: > 0 })
        {
            var scopeIds = await WithDescendants(db, collectionIds, ct);
            query = query.Where(i => scopeIds.Contains(i.CollectionId));
        }
        var items = (await query.ToListAsync(ct)).Where(i => !excluded.Contains(i.Id)).ToList();
        if (items.Count == 0) return "There are no cards to practice there. Tell the user, and offer list_collections to pick another.";
        var progress = await ProgressMap(db, ct);

        var since = DateTimeOffset.UtcNow - RoundWindow;
        bool Recent(LearningItem i) => i.Id == justAsked
            || progress.GetValueOrDefault(i.Id)?.LastReviewedAt is { } r && DateTimeOffset.TryParse(r, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d > since;

        var ordered = items
            .Select(i => (Item: i, Progress: progress.GetValueOrDefault(i.Id)))
            .OrderBy(x => IsNew(x.Progress) ? 0 : 1)
            .ThenBy(x => x.Progress?.StrengthScore ?? 0)
            .ThenBy(x => x.Progress?.LastReviewedAt is { } r && DateTimeOffset.TryParse(r, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTimeOffset.MaxValue)
            .ThenBy(x => x.Item.Position ?? double.MaxValue)
            .ThenBy(x => x.Item.Title, StringComparer.CurrentCulture)
            .ToList();
        var fresh = ordered.Where(x => !Recent(x.Item)).ToList();
        var roundDone = fresh.Count == 0;
        // Once everything was asked, go round again oldest-asked first.
        var (item, p) = roundDone
            ? ordered.Where(x => x.Item.Id != justAsked).OrderBy(x => x.Progress?.LastReviewedAt is { } r && DateTimeOffset.TryParse(r, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTimeOffset.MinValue).FirstOrDefault() is { Item: not null } o ? o : ordered[0]
            : fresh[0];

        var collection = await db.Collections.AsNoTracking().Where(c => c.Id == item.CollectionId).Select(c => c.Title).FirstOrDefaultAsync(ct);
        var head = roundDone && announceRound
            ? $"ROUND COMPLETE: all {items.Count} cards here were asked in the last {RoundWindow.TotalMinutes:0} minutes. Tell the user in one line, then go on with this question (a new round) unless they want another collection.\n\n"
            : "";
        return $"""
            {head}NEXT QUESTION · card {item.Id} · {collection} · {(roundDone ? "another round" : $"{fresh.Count} of {items.Count} left this round")} · {Describe(p)}

            {Question(item)}

            → Ask the user this question. No hints, no answer.
            → When they reply, call check_answer with cardId "{item.Id}" and their reply.
            """;
    }

    [McpServerTool(Name = "search_cards", ReadOnly = true, Title = "Search cards")]
    [Description("Finds cards by words in their question, collection or category name (e.g. \"persian connectors\"), best matches first. Cards are mostly in English: search in English. Returns card ids, questions and collection ids, not answers.")]
    public static async Task<string> SearchCards(
        AppDbContext db,
        [Description("Words to look for.")] string query,
        [Description("Maximum results (1-30).")] int limit = 10,
        CancellationToken ct = default)
    {
        var found = await FindCards(db, query, Math.Clamp(limit, 1, 30), ct);
        if (found.Count == 0) return $"No card or collection mentions \"{query}\". Try list_collections.";

        var ids = found.Select(f => f.Id).ToList();
        var progress = await db.CardProgress.AsNoTracking().Where(p => ids.Contains(p.LearningItemId))
            .ToDictionaryAsync(p => p.LearningItemId, ct);
        var sb = new StringBuilder();
        foreach (var f in found)
            sb.Append($"- card {f.Id} · collection {f.CollectionId} ({f.Path}) · {Describe(progress.GetValueOrDefault(f.Id))}: {f.Title}\n");
        return sb.ToString();
    }

    public record FoundCard(string Id, string Title, string CollectionId, string Path);

    /// <summary>
    /// Cards ranked by how many of the query's words appear in the question or
    /// in the collection path above it ("Persian / 5 Grammar / 5.1 Connectors"),
    /// accents and case ignored. A question match counts double.
    /// </summary>
    private static async Task<List<FoundCard>> FindCards(AppDbContext db, string query, int limit, CancellationToken ct)
    {
        var words = Fold(query).Split([' ', ',', '.', '?', '!', '"', '\'', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 2).Distinct().ToList();
        if (words.Count == 0) return [];

        var collections = await db.Collections.AsNoTracking().Select(c => new { c.Id, c.Title, c.ParentId, c.CategoryId }).ToDictionaryAsync(c => c.Id, ct);
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Title, ct);
        var paths = new Dictionary<string, string>();
        string PathOf(string id)
        {
            if (paths.TryGetValue(id, out var known)) return known;
            var parts = new List<string>();
            for (var cur = id; cur is not null && collections.TryGetValue(cur, out var c) && parts.Count < 10; cur = c.ParentId)
            {
                parts.Insert(0, c.Title);
                // The category ("Persian") once, above the top-level collection.
                var top = c.ParentId is null || !collections.ContainsKey(c.ParentId);
                if (top && c.CategoryId is not null && categories.TryGetValue(c.CategoryId, out var cat)) parts.Insert(0, cat);
            }
            return paths[id] = string.Join(" / ", parts);
        }

        var excluded = await ExcludedIds(db, ct);
        var items = await db.LearningItems.AsNoTracking().Select(i => new { i.Id, i.Title, i.CollectionId, i.Position }).ToListAsync(ct);
        return items
            .Where(i => !excluded.Contains(i.Id))
            .Select(i =>
            {
                var title = Fold(i.Title);
                var path = Fold(PathOf(i.CollectionId));
                var score = words.Sum(w => (title.Contains(w) ? 2 : 0) + (path.Contains(w) ? 1 : 0));
                return (Item: i, Score: score);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => PathOf(x.Item.CollectionId), StringComparer.Ordinal)
            .ThenBy(x => x.Item.Position ?? double.MaxValue)
            .Take(limit)
            .Select(x => new FoundCard(x.Item.Id, x.Item.Title, x.Item.CollectionId, PathOf(x.Item.CollectionId)))
            .ToList();
    }

    // Lowercase without accents, so "Persa" finds "persa" and "conexión" finds "conexion".
    private static string Fold(string text)
    {
        var d = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string([.. d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
    }

    // ---- helpers ----

    /// <summary>
    /// Collection ids however a chat model sends them: a JSON list, one id,
    /// ids separated by commas, or the singular parameter. ChatGPT sent a
    /// plain string where a list was declared, and the call failed.
    /// </summary>
    private static string[]? Ids(JsonElement? many, string? one)
    {
        var ids = new List<string>();
        void Add(string? text)
        {
            foreach (var part in (text ?? "").Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries))
                if (part.Trim().Trim('"', '\'', '[', ']') is { Length: > 0 } id) ids.Add(id);
        }
        if (many is { } m)
        {
            if (m.ValueKind == JsonValueKind.String) Add(m.GetString());
            else if (m.ValueKind == JsonValueKind.Array)
                foreach (var e in m.EnumerateArray()) Add(e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText());
        }
        Add(one);
        return ids.Count > 0 ? [.. ids.Distinct()] : null;
    }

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
