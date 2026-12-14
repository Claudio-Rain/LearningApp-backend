using System.ComponentModel;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using Persistence;

namespace API.Mcp;

// ChatGPT's plain connectors (outside developer mode) and its deep research
// only use two tools, with these exact names and result shapes: `search`
// returns {"results":[{id,title,url}]}, `fetch` returns {id,title,text,url}.
// Both answer as JSON text.
public sealed partial class StudyTools
{
    private const string AppUrl = "https://learningapp.alwaysdata.net";

    [McpServerTool(Name = "search", ReadOnly = true, Title = "Search cards (ChatGPT)")]
    [Description("Searches the user's flashcards by words in the question, collection or category name. Cards are mostly in English: search in English. Returns card ids, questions and links; use fetch for a card's full answer.")]
    public static async Task<string> Search(
        AppDbContext db,
        [Description("Words to look for in the questions.")] string query,
        CancellationToken ct = default)
    {
        var found = await FindCards(db, query, 20, ct);
        var results = new JsonArray([.. found.Select(i => (JsonNode)new JsonObject
        {
            ["id"] = i.Id,
            ["title"] = $"{i.Title} ({i.Path})",
            ["url"] = $"{AppUrl}/c/{i.CollectionId}/{i.Id}",
        })]);
        return new JsonObject { ["results"] = results }.ToJsonString(WidgetAlt.Readable);
    }

    [McpServerTool(Name = "fetch", ReadOnly = true, Title = "Read a card (ChatGPT)")]
    [Description("A flashcard's question and full answer, by the id that search returned.")]
    public static async Task<string> Fetch(
        AppDbContext db,
        [Description("The card id from search.")] string id,
        CancellationToken ct = default)
    {
        var item = await db.LearningItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return new JsonObject { ["id"] = id, ["title"] = "Not found", ["text"] = $"No card with id {id}.", ["url"] = AppUrl }.ToJsonString();
        var collection = await db.Collections.AsNoTracking().Where(c => c.Id == item.CollectionId).Select(c => c.Title).FirstOrDefaultAsync(ct);
        return new JsonObject
        {
            ["id"] = item.Id,
            ["title"] = item.Title,
            ["text"] = $"QUESTION:\n{Question(item)}\n\nANSWER:\n{CardText.ToMarkdown(item.Content)}",
            ["url"] = $"{AppUrl}/c/{item.CollectionId}/{item.Id}",
            ["metadata"] = new JsonObject { ["collection"] = collection ?? "" },
        }.ToJsonString(WidgetAlt.Readable);
    }
}
