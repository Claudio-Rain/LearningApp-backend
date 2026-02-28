namespace Domain;

public class MediaAsset
{
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string LearningItemId { get; set; } = default!;
    public LearningItem LearningItem { get; set; } = default!;

    public required string StorageKey { get; set; } // ruta interna
    public required string MimeType { get; set; }

    public long FileSize { get; set; }

    public DateTimeOffset DateCreated { get; set; } = DateTimeOffset.UtcNow;
}