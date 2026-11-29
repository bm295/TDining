using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace TDining.Api.Infrastructure.Persistence;

// EnsureCreated does not add tables or columns to an existing SQLite database.
public static class RestaurantSchemaUpgrade
{
    public static async Task ApplyAsync(TDiningDbContext db, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var command = db.Database.GetDbConnection().CreateCommand())
            {
                command.Transaction = transaction.GetDbTransaction();
                command.CommandText = "PRAGMA table_info(orders)";
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) columns.Add(reader.GetString(1));
            }
            if (!columns.Contains("RefundedAmountVnd"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE orders ADD COLUMN RefundedAmountVnd TEXT NOT NULL DEFAULT '0.0'", ct);
            if (!columns.Contains("ReservationId"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE orders ADD COLUMN ReservationId TEXT NULL", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_orders_ReservationId ON orders (ReservationId)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS inventory_adjustments (Id TEXT NOT NULL PRIMARY KEY, InventoryItemId TEXT NOT NULL, Amount TEXT NOT NULL, Reason TEXT NOT NULL, CreatedAtUtc TEXT NOT NULL)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS refunds (Id TEXT NOT NULL PRIMARY KEY, OrderId TEXT NOT NULL, AmountVnd TEXT NOT NULL, Reason TEXT NOT NULL, RefundedAtUtc TEXT NOT NULL)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS staff_members (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS staff_shifts (Id TEXT NOT NULL PRIMARY KEY, StaffMemberId TEXT NOT NULL, ClockedInAtUtc TEXT NOT NULL, ClockedOutAtUtc TEXT NULL)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_staff_shifts_StaffMemberId ON staff_shifts (StaffMemberId) WHERE ClockedOutAtUtc IS NULL", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS staff_logins (StaffMemberId TEXT NOT NULL PRIMARY KEY, Username TEXT NOT NULL, NormalizedUsername TEXT NOT NULL, PasswordHash TEXT NOT NULL, Role INTEGER NOT NULL, SessionStamp TEXT NOT NULL, FOREIGN KEY (StaffMemberId) REFERENCES staff_members(Id) ON DELETE CASCADE)", ct);
            var loginColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var command = db.Database.GetDbConnection().CreateCommand())
            {
                command.Transaction = transaction.GetDbTransaction();
                command.CommandText = "PRAGMA table_info(staff_logins)";
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) loginColumns.Add(reader.GetString(1));
            }
            if (!loginColumns.Contains("SessionStamp"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE staff_logins ADD COLUMN SessionStamp TEXT NOT NULL DEFAULT ''", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_staff_logins_NormalizedUsername ON staff_logins (NormalizedUsername)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS audit_log_entries (Id TEXT NOT NULL PRIMARY KEY, ActorStaffId TEXT NULL, Action TEXT NOT NULL, EntityType TEXT NOT NULL, EntityId TEXT NOT NULL, ChangedFields TEXT NOT NULL, OccurredAtUtc TEXT NOT NULL)", ct);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS IX_audit_log_entries_OccurredAtUtc ON audit_log_entries (OccurredAtUtc)", ct);
            await transaction.CommitAsync(ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
