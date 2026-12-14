using Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Persistence;

public class AppDbContext(DbContextOptions options) : IdentityDbContext<User>(options)
{
    public required DbSet<Collection> Collections { get; set; }
    public required DbSet<LearningItem> LearningItems { get; set; }
    public required DbSet<Category> Categories { get; set; }
    public required DbSet<CardProgress> CardProgress { get; set; }
    public required DbSet<AttemptLog> AttemptLogs { get; set; }
    public required DbSet<ExcludedItem> ExcludedItems { get; set; }
    public required DbSet<AppSetting> AppSettings { get; set; }
    public required DbSet<SharedItem> SharedItems { get; set; }
    public required DbSet<Deletion> Deletions { get; set; }

    /// <summary>
    /// The tables devices keep a copy of. Each has an "UpdatedAt" the database
    /// sets on every insert and update, and its deletes are logged in Deletions
    /// (triggers in the SyncChangeTracking migration), so a device can ask for
    /// only what changed since it last synced.
    /// </summary>
    public static readonly Type[] SyncedTypes =
    [
        typeof(Category), typeof(Collection), typeof(LearningItem), typeof(CardProgress),
        typeof(AttemptLog), typeof(ExcludedItem), typeof(AppSetting),
    ];

    public const string UpdatedAt = "UpdatedAt";

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Like Firestore, references between tables are plain ids with no foreign
        // keys: migrated data may hold orphans, and the frontend already deletes
        // children itself. Index the ids the frontend queries by.
        builder.Entity<Collection>().HasIndex(c => c.ParentId);
        builder.Entity<LearningItem>().HasIndex(i => i.CollectionId);
        builder.Entity<CardProgress>().HasIndex(p => p.LearningItemId);
        builder.Entity<AttemptLog>().HasIndex(l => l.LearningItemId);
        builder.Entity<ExcludedItem>().HasIndex(e => e.LearningItemId);

        builder.Entity<AppSetting>().HasKey(s => s.Key);

        builder.Entity<SharedItem>().HasKey(s => s.Token);
        builder.Entity<SharedItem>().HasIndex(s => s.LearningItemId).IsUnique();

        // A shadow property: the database owns it (default + trigger), EF never
        // writes it, and it stays out of the JSON the API sends.
        foreach (var type in SyncedTypes)
        {
            builder.Entity(type).Property<DateTimeOffset>(UpdatedAt)
                .HasDefaultValueSql("clock_timestamp()")
                .ValueGeneratedOnAddOrUpdate();
            builder.Entity(type).HasIndex(UpdatedAt);
        }

        builder.Entity<Deletion>().Property(d => d.DeletedAt).HasDefaultValueSql("clock_timestamp()");
        builder.Entity<Deletion>().HasIndex(d => d.DeletedAt);
    }
}
