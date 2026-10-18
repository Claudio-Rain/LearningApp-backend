using System.Text.Json;

namespace Domain;

/// <summary>
/// One settings document per key, like Firestore's app_settings collection
/// (today only "content_widget"). The value is stored as-is in jsonb.
/// </summary>
public class AppSetting
{
    public required string Key { get; set; }
    public required JsonDocument Value { get; set; }
}
