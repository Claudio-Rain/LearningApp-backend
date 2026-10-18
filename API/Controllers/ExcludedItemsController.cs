using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

// Mirrors the frontend's src/database/remote/excludedItems.ts.
public class ExcludedItemsController(AppDbContext context) : BaseApiController
{
    // getExcludedItems
    [HttpGet]
    public async Task<ActionResult<List<ExcludedItem>>> GetExcludedItems() =>
        await context.ExcludedItems.AsNoTracking().ToListAsync();

    // addExcludedItem: the server picks the id and returns it
    [HttpPost]
    public async Task<ActionResult<string>> AddExcludedItem(ExcludedItem item)
    {
        item.Id = Guid.NewGuid().ToString();
        context.ExcludedItems.Add(item);
        await context.SaveChangesAsync();
        return item.Id;
    }

    // setExcludedItem: create or replace under the client's id
    [HttpPut("{id}")]
    public async Task<IActionResult> SetExcludedItem(string id, ExcludedItem item)
    {
        item.Id = id;
        var existing = await context.ExcludedItems.FindAsync(id);
        if (existing is null) context.ExcludedItems.Add(item);
        else context.Entry(existing).CurrentValues.SetValues(item);

        await context.SaveChangesAsync();
        return NoContent();
    }

    // setExcludedItems: many rows in one request, in one transaction (the
    // writeBatch replacement). Building a study set can exclude hundreds at once.
    [HttpPut]
    public async Task<IActionResult> SetExcludedItems(List<ExcludedItem> items)
    {
        // Last one wins when the same id appears twice.
        var latest = items.GroupBy(i => i.Id).Select(g => g.Last()).ToList();
        var ids = latest.Select(i => i.Id).ToList();
        var existing = await context.ExcludedItems
            .Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id);

        foreach (var item in latest)
        {
            if (existing.TryGetValue(item.Id, out var row)) context.Entry(row).CurrentValues.SetValues(item);
            else context.ExcludedItems.Add(item);
        }

        await context.SaveChangesAsync();
        return NoContent();
    }

    // deleteExcludedItem: like deleteDoc, a missing row is not an error
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteExcludedItem(string id)
    {
        await context.ExcludedItems.Where(e => e.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }
}
