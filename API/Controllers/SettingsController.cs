using System.Text.Json;
using Domain;
using Microsoft.AspNetCore.Mvc;
using Persistence;

namespace API.Controllers;

// Firestore's app_settings/{key} documents, e.g. /api/settings/content_widget.
[ApiController]
[Route("api/settings")]
public class SettingsController(AppDbContext context) : ControllerBase
{
    [HttpGet("{key}")]
    public async Task<ActionResult<JsonDocument>> Get(string key)
    {
        var setting = await context.AppSettings.FindAsync(key);
        if (setting is null) return NotFound();
        return setting.Value;
    }

    // setDoc: replaces the whole document
    [HttpPut("{key}")]
    public async Task<IActionResult> Set(string key, JsonDocument value)
    {
        var setting = await context.AppSettings.FindAsync(key);
        if (setting is null) context.AppSettings.Add(new AppSetting { Key = key, Value = value });
        else setting.Value = value;

        await context.SaveChangesAsync();
        return NoContent();
    }
}
