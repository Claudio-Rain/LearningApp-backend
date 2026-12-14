using System.Data;
using System.Globalization;
using System.Text.Json;
using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

/// <summary>
/// Everything a device needs to catch up, in one request: the rows of every
/// synced table that changed since its last sync, and the ids deleted since.
/// Without `since` it returns every row (a device's first sync).
///
/// The device keeps the returned `cursor` and sends it back as `since` next
/// time. Rows are stamped by the database (UpdatedAt, see SyncChangeTracking),
/// so the device's own clock never matters.
/// </summary>
[ApiController]
public class SyncController(AppDbContext context) : ControllerBase
{
    /// <summary>
    /// A write is stamped while its transaction runs but only seen once it
    /// commits, so a row can carry a stamp a little older than a cursor handed
    /// out meanwhile. Every request looks back this much further than `since`:
    /// a few rows come twice, which the device's merge shrugs off, and none
    /// are missed.
    /// </summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromSeconds(60);

    /// <param name="Full">True when `since` was not given: these are all the rows, not changes.</param>
    /// <param name="Settings">AppSettings by key (e.g. "content_widget").</param>
    /// <param name="Deleted">Ids deleted since `since`, by table (same names as above). Apply them before the rows:
    /// a row deleted and then created again under its id is in both.</param>
    public record Changes(
        string Cursor,
        bool Full,
        List<Category> Categories,
        List<Collection> Collections,
        List<LearningItem> LearningItems,
        List<CardProgress> CardProgress,
        List<AttemptLog> AttemptLogs,
        List<ExcludedItem> ExcludedItems,
        Dictionary<string, JsonDocument> Settings,
        Dictionary<string, List<string>> Deleted);

    [HttpGet("api/sync/changes")]
    public async Task<ActionResult<Changes>> GetChanges([FromQuery] string? since)
    {
        DateTimeOffset? from = null;
        if (since is not null)
        {
            if (!DateTimeOffset.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
                return BadRequest("since must be a cursor returned by this endpoint");
            from = parsed.ToUniversalTime() - Overlap;
        }

        // One snapshot for every table, so the lists agree with each other and
        // with the cursor (taken by the snapshot's first statement).
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var cursor = await context.Database
            .SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"")
            .SingleAsync();

        var settings = await Changed(context.AppSettings, from).ToListAsync();
        var changes = new Changes(
            Cursor: cursor.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            Full: from is null,
            Categories: await Changed(context.Categories, from).ToListAsync(),
            Collections: await Changed(context.Collections, from).ToListAsync(),
            LearningItems: await Changed(context.LearningItems, from).ToListAsync(),
            CardProgress: await Changed(context.CardProgress, from).ToListAsync(),
            AttemptLogs: await Changed(context.AttemptLogs, from).ToListAsync(),
            ExcludedItems: await Changed(context.ExcludedItems, from).ToListAsync(),
            Settings: settings.ToDictionary(s => s.Key, s => s.Value),
            Deleted: from is null ? [] : await DeletedSince(from.Value));
        await tx.CommitAsync();
        return changes;
    }

    /// <summary>A device's pending rows, any table left out or empty.</summary>
    public record Push(
        List<Category>? Categories,
        List<Collection>? Collections,
        List<LearningItem>? LearningItems,
        List<CardProgress>? CardProgress,
        List<AttemptLog>? AttemptLogs,
        List<ExcludedItem>? ExcludedItems);

    /// <summary>
    /// Every pending row of a device in one request and one transaction, each
    /// created or replaced under its id (like the per-table PUTs). Either all
    /// of it is saved or none, so the device marks them all synced or retries.
    /// </summary>
    [HttpPost("api/sync/push")]
    public async Task<IActionResult> PushChanges(Push push)
    {
        await context.SaveRetryingInsertRaceAsync(async () =>
        {
            await Stage(context.Categories, push.Categories);
            await Stage(context.Collections, push.Collections);
            await Stage(context.LearningItems, push.LearningItems);
            await Stage(context.CardProgress, push.CardProgress);
            await Stage(context.AttemptLogs, push.AttemptLogs);
            await Stage(context.ExcludedItems, push.ExcludedItems);
        });
        return NoContent();
    }

    private async Task Stage<T>(DbSet<T> set, List<T>? rows) where T : Entity
    {
        if (rows is not { Count: > 0 }) return;
        // Last one wins when the same id appears twice.
        var latest = rows.GroupBy(r => r.Id).Select(g => g.Last()).ToList();
        var ids = latest.Select(r => r.Id).ToList();
        var existing = await set.Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        foreach (var row in latest)
        {
            if (existing.TryGetValue(row.Id, out var current)) context.Entry(current).CurrentValues.SetValues(row);
            else set.Add(row);
        }
    }

    private static IQueryable<T> Changed<T>(DbSet<T> set, DateTimeOffset? from) where T : class =>
        from is null
            ? set.AsNoTracking()
            : set.AsNoTracking().Where(e => EF.Property<DateTimeOffset>(e, AppDbContext.UpdatedAt) > from.Value);

    // The JSON names the device knows each table by.
    private static readonly Dictionary<string, string> ListNames = new()
    {
        ["Categories"] = "categories",
        ["Collections"] = "collections",
        ["LearningItems"] = "learningItems",
        ["CardProgress"] = "cardProgress",
        ["AttemptLogs"] = "attemptLogs",
        ["ExcludedItems"] = "excludedItems",
        ["AppSettings"] = "settings",
    };

    private async Task<Dictionary<string, List<string>>> DeletedSince(DateTimeOffset from)
    {
        var rows = await context.Deletions.AsNoTracking()
            .Where(d => d.DeletedAt > from)
            .Select(d => new { d.TableName, d.RowId })
            .ToListAsync();
        return rows
            .Where(r => ListNames.ContainsKey(r.TableName))
            .GroupBy(r => ListNames[r.TableName])
            .ToDictionary(g => g.Key, g => g.Select(r => r.RowId).Distinct().ToList());
    }
}
