using Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Persistence;

public class AppDbContext(DbContextOptions options) : IdentityDbContext(options)
{
    public required DbSet<Collection> Collections { get; set; }
    public required DbSet<LearningItem> LearningItems { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<LearningItem>()
            .HasOne<Collection>()
            .WithMany(c => c.LearningItems)
            .HasForeignKey(li => li.CollectionId);

        builder.Entity<LearningItem>()
            .HasQueryFilter(li => !li.IsDeleted);

        builder.Entity<Collection>()
            .HasQueryFilter(c => !c.IsDeleted);

        builder.Entity<LearningItem>(entity =>
        {
            entity.Property(e => e.Type)
                .HasConversion<string>();
        });

        var dateTimeConverter = new ValueConverter<DateTimeOffset, DateTimeOffset>(
            v => v.ToUniversalTime(),
            v => v
        );

        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTimeOffset))
                {
                    property.SetValueConverter(dateTimeConverter);
                }
            }
        }
    }
}