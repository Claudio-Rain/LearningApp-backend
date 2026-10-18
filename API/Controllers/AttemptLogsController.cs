using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

// Mirrors the frontend's src/database/remote/attemptLog.ts.
public class AttemptLogsController(AppDbContext context) : BaseApiController
{
    // getAllAttemptLogs, or getAttemptLogs with ?learningItemId=
    [HttpGet]
    public async Task<ActionResult<List<AttemptLog>>> GetAttemptLogs([FromQuery] string? learningItemId)
    {
        var query = context.AttemptLogs.AsNoTracking();
        if (learningItemId is not null) query = query.Where(l => l.LearningItemId == learningItemId);
        return await query.ToListAsync();
    }

    // addAttemptLog: the server picks the id and returns it
    [HttpPost]
    public async Task<ActionResult<string>> AddAttemptLog(AttemptLog log)
    {
        log.Id = Guid.NewGuid().ToString();
        context.AttemptLogs.Add(log);
        await context.SaveChangesAsync();
        return log.Id;
    }

    // setAttemptLog / updateAttemptLog: create or replace under the client's id
    [HttpPut("{id}")]
    public async Task<IActionResult> SetAttemptLog(string id, AttemptLog log)
    {
        log.Id = id;
        var existing = await context.AttemptLogs.FindAsync(id);
        if (existing is null) context.AttemptLogs.Add(log);
        else context.Entry(existing).CurrentValues.SetValues(log);

        await context.SaveChangesAsync();
        return NoContent();
    }

    // deleteAttemptLog: like deleteDoc, a missing row is not an error
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAttemptLog(string id)
    {
        await context.AttemptLogs.Where(l => l.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }

    // deleteAttemptLogsByItemId. learningItemId is required, so this can never
    // empty the whole table.
    [HttpDelete]
    public async Task<IActionResult> DeleteAttemptLogsByItemId([FromQuery] string learningItemId)
    {
        await context.AttemptLogs.Where(l => l.LearningItemId == learningItemId).ExecuteDeleteAsync();
        return NoContent();
    }
}
