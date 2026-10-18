using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

// Mirrors the frontend's src/database/remote/cardProgress.ts.
public class CardProgressController(AppDbContext context) : BaseApiController
{
    // getAllCardProgress, or getCardProgress with ?learningItemId=
    [HttpGet]
    public async Task<ActionResult<List<CardProgress>>> GetCardProgress([FromQuery] string? learningItemId)
    {
        var query = context.CardProgress.AsNoTracking();
        if (learningItemId is not null) query = query.Where(p => p.LearningItemId == learningItemId);
        return await query.ToListAsync();
    }

    // addCardProgress: the server picks the id and returns it
    [HttpPost]
    public async Task<ActionResult<string>> AddCardProgress(CardProgress progress)
    {
        progress.Id = Guid.NewGuid().ToString();
        context.CardProgress.Add(progress);
        await context.SaveChangesAsync();
        return progress.Id;
    }

    // setCardProgress / updateCardProgress: create or replace under the client's id
    [HttpPut("{id}")]
    public async Task<IActionResult> SetCardProgress(string id, CardProgress progress)
    {
        progress.Id = id;
        var existing = await context.CardProgress.FindAsync(id);
        if (existing is null) context.CardProgress.Add(progress);
        else context.Entry(existing).CurrentValues.SetValues(progress);

        await context.SaveChangesAsync();
        return NoContent();
    }

    // deleteCardProgress: like deleteDoc, a missing row is not an error
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCardProgress(string id)
    {
        await context.CardProgress.Where(p => p.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }
}
