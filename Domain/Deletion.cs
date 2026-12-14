namespace Domain;

/// <summary>
/// A row deleted from one of the synced tables, so a device that last synced
/// before it can drop its copy without downloading the whole table again.
/// Written by a database trigger (see the SyncChangeTracking migration), so
/// deletes made outside the API (ExecuteDelete, psql scripts) are caught too.
/// </summary>
public class Deletion
{
    public long Id { get; set; }
    /// <summary>The table the row was in, e.g. "LearningItems".</summary>
    public required string TableName { get; set; }
    /// <summary>The row's key: its Id, or the Key of an AppSetting.</summary>
    public required string RowId { get; set; }
    public DateTimeOffset DeletedAt { get; set; }
}
