namespace Domain;

// Mirrors Collection in the frontend's src/database/types.ts.
public class Collection : Entity
{
    public required string Title { get; set; }
    public string? Description { get; set; }
    // null = uncategorized
    public string? CategoryId { get; set; }
    // The collection this one lives in; null = top level.
    public string? ParentId { get; set; }
    // Position among siblings, set by dragging; null = never placed.
    // A JS number on the frontend, so double rather than int.
    public double? Order { get; set; }
    public bool? Starred { get; set; }
    public int NumberOfItems { get; set; }
    public required string DateCreated { get; set; }
    public required string LastModified { get; set; }
}
