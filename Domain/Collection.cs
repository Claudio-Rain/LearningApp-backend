namespace Domain;

// Mirrors Collection in the frontend's src/database/types.ts.
public class Collection : Entity
{
    public required string Title { get; set; }
    public string? Description { get; set; }
    // null = uncategorized
    public string? CategoryId { get; set; }
    public bool? Starred { get; set; }
    public int NumberOfItems { get; set; }
    public required string DateCreated { get; set; }
    public required string LastModified { get; set; }
}
