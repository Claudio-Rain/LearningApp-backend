using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Persistence;

public static class UpsertExtensions
{
    /// <summary>
    /// Firestore's setDoc: create the row under its key, or replace it whole.
    /// </summary>
    public static Task UpsertAsync<T>(this AppDbContext context, T entity, object key) where T : class =>
        context.SaveRetryingInsertRaceAsync(async () =>
        {
            var set = context.Set<T>();
            var existing = await set.FindAsync(key);
            if (existing is null) set.Add(entity);
            else context.Entry(existing).CurrentValues.SetValues(entity);
        });

    /// <summary>
    /// Stage changes with <paramref name="stage"/> (look rows up, then add or
    /// update them) and save. Two requests that create the same new id at once
    /// both find no row and both insert, and the later one hits the primary key.
    /// Firestore's setDoc never fails there, so neither should this: on that
    /// conflict the tracker is cleared and everything is staged again, now
    /// finding the row, and saved as an update.
    /// </summary>
    public static async Task SaveRetryingInsertRaceAsync(this AppDbContext context, Func<Task> stage)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            await stage();
            try
            {
                await context.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException ex) when (attempt < maxAttempts && IsUniqueViolation(ex))
            {
                context.ChangeTracker.Clear();
            }
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
