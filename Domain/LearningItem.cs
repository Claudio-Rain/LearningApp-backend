using System.Text.Json;

namespace Domain;

// Mirrors LearningItem in the frontend's src/database/types.ts.
public class LearningItem : Entity
{
    public required string CollectionId { get; set; }
    // Plain text, always; the flattened TitleContent when there is one.
    public required string Title { get; set; }
    // Tiptap JSON, stored as jsonb.
    public JsonDocument? TitleContent { get; set; }
    public JsonDocument? Content { get; set; }
    // 1-5 labels, null until labeled.
    public int? Priority { get; set; }
    public int? Difficulty { get; set; }
    // Place in the collection's custom order (ascending, fractional so a move
    // rewrites only the moved item); null until the collection is reordered.
    public double? Position { get; set; }
    // The answer cut to 2-4 lines ("\n" between them) for the "With answer"
    // share picture. Written ahead by content.mjs so sharing costs no API call;
    // cleared whenever the content changes, so it's never stale.
    public string? ShareSummary { get; set; }
    public required string DateCreated { get; set; }
    public required string LastModified { get; set; }
}
