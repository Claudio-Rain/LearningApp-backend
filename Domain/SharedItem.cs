namespace Domain;

/// <summary>
/// A public, read-only link to one card: /s/{Token}. Anyone with the link can
/// read the card's title and content, and nothing else. The token is random
/// and long enough that links can't be guessed; deleting the row revokes it.
/// At most one link per card, so sharing the same card twice gives the same
/// link.
/// </summary>
public class SharedItem
{
    public required string Token { get; set; }
    public required string LearningItemId { get; set; }
    public DateTimeOffset DateCreated { get; set; } = DateTimeOffset.UtcNow;

    // The preview picture link previews (WhatsApp, X...) show. Cards hold SVG,
    // which those apps don't take, so the browser rasterizes the card's first
    // image when the link is made and sends it here. Null = no picture.
    public byte[]? CoverImage { get; set; }
    public string? CoverMimeType { get; set; }
}
