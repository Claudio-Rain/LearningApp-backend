namespace Domain;

public class LearningItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string ContentJson { get; set; }
    public bool IsDeleted { get; set; } = false;
    public required LearningItemType Type { get; set; }
    public required int SchemaVersion { get; set; }
    public DateTimeOffset DateCreated { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset DateUpdated { get; set; } = DateTimeOffset.UtcNow;    
    public Guid CollectionId { get; set; }
}
