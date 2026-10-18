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
        var existing = await context.Collections.FindAsync(id);
        if (existing is null) context.Collections.Add(collection);
        else context.Entry(existing).CurrentValues.SetValues(collection);

        await context.SaveChangesAsync();
        return NoContent();
    }

    // deleteCollection: like deleteDoc, a missing row is not an error
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCollection(string id)
    {
        await context.Collections.Where(c => c.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }
}
