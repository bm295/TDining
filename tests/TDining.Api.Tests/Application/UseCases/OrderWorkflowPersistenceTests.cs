using Microsoft.EntityFrameworkCore;
using TDining.Api.Domain.Entities;
using TDining.Api.Infrastructure.Persistence;

namespace TDining.Api.Tests.Application.UseCases;

public sealed class OrderWorkflowPersistenceTests
{
    [Fact]
    public async Task SchemaUpgrade_PreservesLegacyOrdersAndCanBeRunTwice()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tdining-legacy-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<TDiningDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        try
        {
            await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE orders (Id TEXT PRIMARY KEY, TableCode TEXT NOT NULL, CustomerName TEXT NOT NULL, CreatedAtUtc TEXT NOT NULL, Status INTEGER NOT NULL, LinesJson TEXT NOT NULL, PaidAmountVnd TEXT NOT NULL); INSERT INTO orders VALUES ('AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA', 'T1', 'Linh', '2030-01-01 12:00:00', 3, '[]', '100.0');";
                await command.ExecuteNonQueryAsync();
            }
            await using var db = new TDiningDbContext(options);
            await RestaurantSchemaUpgrade.ApplyAsync(db, CancellationToken.None);
            await RestaurantSchemaUpgrade.ApplyAsync(db, CancellationToken.None);
            var order = await db.Orders.SingleAsync();
            Assert.Equal(100, order.PaidAmountVnd);
            Assert.Equal(0, order.RefundedAmountVnd);
            Assert.Null(order.ReservationId);
            order.ApplyRefund(25);
            await db.SaveChangesAsync();
            Assert.Equal(25, order.RefundedAmountVnd);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ConcurrentTransitions_RejectStaleStateAndPreserveCommittedTransition()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tdining-workflow-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<TDiningDbContext>().UseSqlite($"Data Source={path}").Options;
        try
        {
            var id = Guid.NewGuid();
            await using (var setup = new TDiningDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                var order = new Order(id, "T1", "Linh", DateTime.UtcNow);
                order.AddItem(Guid.NewGuid(), "Pho", 1, 100);
                setup.Orders.Add(order);
                await setup.SaveChangesAsync();
            }

            await using var first = new TDiningDbContext(options);
            await using var second = new TDiningDbContext(options);
            var firstOrder = await first.Orders.SingleAsync();
            var staleOrder = await second.Orders.SingleAsync();
            firstOrder.SendToKitchen();
            staleOrder.ApplyPayment(100);
            await first.SaveChangesAsync();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
            await using var reloaded = new TDiningDbContext(options);
            var persisted = await reloaded.Orders.SingleAsync();
            Assert.Equal(OrderStatus.Preparing, persisted.Status);
            Assert.Equal(0, persisted.PaidAmountVnd);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
