using System.Text.Json.Serialization;

namespace Domain;

// Mirrors AttemptLog in the frontend's src/database/types.ts (snake_case JSON).
public class AttemptLog : Entity
{
    [JsonPropertyName("learning_item_id")]
    public required string LearningItemId { get; set; }

    [JsonPropertyName("is_correct")]
    public bool IsCorrect { get; set; }

    [JsonPropertyName("ease_score")]
    public double EaseScore { get; set; }

    [JsonPropertyName("created_at")]
    public required string CreatedAt { get; set; }
}
