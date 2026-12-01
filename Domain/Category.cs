namespace Domain;

// Mirrors Category in the frontend's src/database/types.ts.
public class Category : Entity
{
    public required string Title { get; set; }
    // Hex color for the chip, e.g. '#1976D2'.
    public string? Color { get; set; }
    // null = root category.
    public string? ParentId { get; set; }
    // Position in the filter panel, set by dragging. null = never placed.
    public double? Order { get; set; }
    public required string DateCreated { get; set; }
    public required string LastModified { get; set; }
}
