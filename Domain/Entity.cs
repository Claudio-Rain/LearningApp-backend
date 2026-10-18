namespace Domain;

// Ids are strings so existing Firestore ids survive the migration.
public abstract class Entity
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
}
