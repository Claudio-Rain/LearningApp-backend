using System.Text.Json;
using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

// Mirrors the frontend's src/database/remote/learningItems.ts.
public class LearningItemsController(AppDbContext context) : BaseApiController
{
    // getLearningItems
    [HttpGet]
    public async Task<ActionResult<List<LearningItem>>> GetLearningItems([FromQuery] string collectionId) =>
        await context.LearningItems.AsNoTracking()
            .Where(i => i.CollectionId == collectionId)
            .ToListAsync();

    // addLearningItem: the server picks the id and returns it
    [HttpPost]
    public async Task<ActionResult<string>> AddLearningItem(LearningItem item)
    {
        item.Id = Guid.NewGuid().ToString();
        context.LearningItems.Add(item);
        await context.SaveChangesAsync();
        return item.Id;
    }

    // setLearningItem / updateLearningItem: create or replace under the client's id
    [HttpPut("{id}")]
    public async Task<IActionResult> SetLearningItem(string id, LearningItem item)
    {
        item.Id = id;
        var existing = await context.LearningItems.FindAsync(id);
        if (existing is null) context.LearningItems.Add(item);
        else context.Entry(existing).CurrentValues.SetValues(item);

        await context.SaveChangesAsync();
        return NoContent();
    }

    public record TitleUpdate(string Title, JsonDocument? TitleContent, string LastModified);

    // updateLearningItemTitle: both halves of the title at once. A missing
    // titleContent clears it, so an item edited back to plain text doesn't keep
    // a stale rich title.
    [HttpPatch("{id}/title")]
    public async Task<IActionResult> UpdateLearningItemTitle(string id, TitleUpdate update)
    {
        var item = await context.LearningItems.FindAsync(id);
        if (item is null) return NotFound();

        item.Title = update.Title;
        item.TitleContent = update.TitleContent;
        item.LastModified = update.LastModified;

        await context.SaveChangesAsync();
        return NoContent();
    }

    // updateLearningItemLabels: only the labels, never the content. A key left
    // out keeps its label; null clears it back to unlabeled. That difference is
    // why the body is read as raw JSON instead of a record.
    [HttpPatch("{id}/labels")]
    public async Task<IActionResult> UpdateLearningItemLabels(string id, JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object) return BadRequest("Expected a JSON object");

        var item = await context.LearningItems.FindAsync(id);
        if (item is null) return NotFound();

        if (patch.TryGetProperty("priority", out var priority)) item.Priority = ReadLabel(priority);
        if (patch.TryGetProperty("difficulty", out var difficulty)) item.Difficulty = ReadLabel(difficulty);
        if (patch.TryGetProperty("lastModified", out var lastModified)) item.LastModified = lastModified.GetString()!;

        await context.SaveChangesAsync();
        return NoContent();
    }

    // deleteLearningItem: like deleteDoc, a missing row is not an error
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteLearningItem(string id)
    {
        await context.LearningItems.Where(i => i.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }

    private static int? ReadLabel(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? null : value.GetInt32();
}
