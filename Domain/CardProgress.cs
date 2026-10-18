using System.Text.Json.Serialization;

namespace Domain;

// Mirrors CardProgress in the frontend's src/database/types.ts, which uses
// snake_case names; the JSON keeps them so the frontend needs no renames.
public class CardProgress : Entity
{
    [JsonPropertyName("learning_item_id")]
    public required string LearningItemId { get; set; }

    [JsonPropertyName("strength_score")]
    public double StrengthScore { get; set; }

    [JsonPropertyName("last_reviewed_at")]
    public required string LastReviewedAt { get; set; }

    [JsonPropertyName("weighted_attempts")]
    public double WeightedAttempts { get; set; }

    [JsonPropertyName("total_attempts")]
    public int TotalAttempts { get; set; }
}
