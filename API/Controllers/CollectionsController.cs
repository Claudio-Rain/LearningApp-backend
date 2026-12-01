using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

// Mirrors the frontend's src/database/remote/collections.ts.
public class CollectionsController(AppDbContext context) : BaseApiController
{
    // getCollections
    [HttpGet]
    public async Task<ActionResult<List<Collection>>> GetCollections() =>
        await context.Collections.AsNoTracking().ToListAsync();

    // addCollection: the server picks the id and returns it
    [HttpPost]
    public async Task<ActionResult<string>> AddCollection(Collection collection)
    {
        collection.Id = Guid.NewGuid().ToString();
        context.Collections.Add(collection);
        await context.SaveChangesAsync();
        return collection.Id;
    }

    // setCollection / updateCollection: create or replace under the client's id
    [HttpPut("{id}")]
    public async Task<IActionResult> SetCollection(string id, Collection collection)
    {
        collection.Id = id;
        await context.UpsertAsync(collection, id);
        return NoContent();
    }

    // deleteCollection: the collection with everything inside it (sub-collections,
    // their items and the items' study history), in one transaction, so the
    // client makes a single call. A missing row is not an error.
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCollection(string id)
    {
        var children = (await context.Collections.AsNoTracking()
                .Where(c => c.ParentId != null).Select(c => new { c.Id, c.ParentId }).ToListAsync())
            .ToLookup(c => c.ParentId!, c => c.Id);
        var ids = new HashSet<string> { id };
        var queue = new Queue<string>([id]);
        while (queue.TryDequeue(out var current))
            foreach (var child in children[current])
                if (ids.Add(child)) queue.Enqueue(child);

        await using var tx = await context.Database.BeginTransactionAsync();
        var itemIds = context.LearningItems.Where(i => ids.Contains(i.CollectionId)).Select(i => i.Id);
        await context.AttemptLogs.Where(a => itemIds.Contains(a.LearningItemId)).ExecuteDeleteAsync();
        await context.CardProgress.Where(p => itemIds.Contains(p.LearningItemId)).ExecuteDeleteAsync();
        await context.ExcludedItems.Where(e => itemIds.Contains(e.LearningItemId)).ExecuteDeleteAsync();
        await context.LearningItems.Where(i => ids.Contains(i.CollectionId)).ExecuteDeleteAsync();
        await context.Collections.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync();
        await tx.CommitAsync();
        return NoContent();
    }
}
