namespace Domain;

// Mirrors ExcludedItem in the frontend's src/database/types.ts.
public class ExcludedItem : Entity
{
    public required string LearningItemId { get; set; }
    public required string DateCreated { get; set; }
    public required string LastModified { get; set; }
}
