using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TDining.Api.Domain.Entities;
using TDining.Api.Infrastructure.Outbox;
using System.Security.Claims;

namespace TDining.Api.Infrastructure.Persistence;

public sealed class TDiningDbContext(DbContextOptions<TDiningDbContext> options, IHttpContextAccessor? httpContextAccessor = null) : DbContext(options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InventoryAdjustment> InventoryAdjustments => Set<InventoryAdjustment>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<StaffShift> StaffShifts => Set<StaffShift>();
    public DbSet<StaffLogin> StaffLogins => Set<StaffLogin>();
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var recipeConverter = new ValueConverter<Dictionary<Guid, int>, string>(
            recipe => JsonSerializer.Serialize(recipe, JsonOptions),
            json => string.IsNullOrWhiteSpace(json)
                ? new Dictionary<Guid, int>()
                : JsonSerializer.Deserialize<Dictionary<Guid, int>>(json, JsonOptions) ?? new Dictionary<Guid, int>());
        var recipeComparer = new ValueComparer<Dictionary<Guid, int>>(
            (left, right) => Serialize(left) == Serialize(right),
            value => Serialize(value).GetHashCode(),
            value => DeserializeDictionary(Serialize(value)));
        var orderLineConverter = new ValueConverter<List<OrderLine>, string>(
            lines => JsonSerializer.Serialize(lines, JsonOptions),
            json => string.IsNullOrWhiteSpace(json)
                ? new List<OrderLine>()
                : JsonSerializer.Deserialize<List<OrderLine>>(json, JsonOptions) ?? new List<OrderLine>());
        var orderLineComparer = new ValueComparer<List<OrderLine>>(
            (left, right) => Serialize(left) == Serialize(right),
            value => Serialize(value).GetHashCode(),
            value => DeserializeLines(Serialize(value)));

        modelBuilder.Entity<DiningTable>(entity =>
        {
            entity.ToTable("tables");
            entity.HasKey(table => table.Code);
            entity.Property(table => table.Code).HasMaxLength(20);
            entity.Property(table => table.Status).IsConcurrencyToken();
        });

        modelBuilder.Entity<MenuItem>(entity =>
        {
            entity.ToTable("menu_items");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200);
            entity.Property(item => item.Category).HasMaxLength(100);
            entity.Property(item => item.Recipe)
                .HasColumnName("RecipeJson")
                .HasConversion(recipeConverter)
                .Metadata.SetValueComparer(recipeComparer);
        });

        modelBuilder.Entity<InventoryItem>(entity =>
        {
            entity.ToTable("inventory_items");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(200);
            entity.Property(item => item.Unit).HasMaxLength(50);
            entity.Property(item => item.Quantity).IsConcurrencyToken();
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(order => order.Id);
            entity.Property(order => order.TableCode).HasMaxLength(20);
            entity.Property(order => order.CustomerName).HasMaxLength(200);
            entity.Property(order => order.Status).IsConcurrencyToken();
            entity.Property(order => order.PaidAmountVnd).IsConcurrencyToken();
            entity.Property(order => order.RefundedAmountVnd).IsConcurrencyToken();
            entity.HasIndex(order => order.ReservationId).IsUnique();
            entity.Property(order => order.Lines)
                .HasColumnName("LinesJson")
                .HasConversion(orderLineConverter)
                .Metadata.SetValueComparer(orderLineComparer);
            entity.Property(order => order.Lines).IsConcurrencyToken();
            entity.Ignore(order => order.TotalAmountVnd);
            entity.Ignore(order => order.IsFullyPaid);
            entity.Ignore(order => order.DomainEvents);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments");
            entity.HasKey(payment => payment.Id);
        });

        modelBuilder.Entity<Reservation>(entity =>
        {
            entity.ToTable("reservations");
            entity.HasKey(reservation => reservation.Id);
            entity.Property(reservation => reservation.CustomerName).HasMaxLength(200);
            entity.Property(reservation => reservation.PhoneNumber).HasMaxLength(50);
            entity.Property(reservation => reservation.Note).HasMaxLength(500);
            entity.Property(reservation => reservation.Status).IsConcurrencyToken();
        });

        modelBuilder.Entity<InventoryAdjustment>(entity => { entity.ToTable("inventory_adjustments"); entity.HasKey(x => x.Id); });
        modelBuilder.Entity<Refund>(entity => { entity.ToTable("refunds"); entity.HasKey(x => x.Id); });
        modelBuilder.Entity<StaffMember>(entity => { entity.ToTable("staff_members"); entity.HasKey(x => x.Id); });
        modelBuilder.Entity<StaffLogin>(entity =>
        {
            entity.ToTable("staff_logins");
            entity.HasKey(x => x.StaffMemberId);
            entity.HasIndex(x => x.NormalizedUsername).IsUnique();
            entity.Property(x => x.SessionStamp).IsConcurrencyToken();
            entity.HasOne<StaffMember>().WithOne().HasForeignKey<StaffLogin>(x => x.StaffMemberId);
        });
        modelBuilder.Entity<AuditLogEntry>(entity =>
        {
            entity.ToTable("audit_log_entries");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.OccurredAtUtc);
        });
        modelBuilder.Entity<StaffShift>(entity =>
        {
            entity.ToTable("staff_shifts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ClockedOutAtUtc).IsConcurrencyToken();
            entity.HasIndex(x => x.StaffMemberId).IsUnique().HasFilter("\"ClockedOutAtUtc\" IS NULL");
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Type).HasMaxLength(250);
            entity.Property(message => message.Payload).HasColumnType("TEXT");
            entity.HasIndex(message => new { message.ProcessedOnUtc, message.OccurredOnUtc });
        });
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var principal = httpContextAccessor?.HttpContext?.User;
        Guid? actor = principal?.Identity?.IsAuthenticated == true && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ? actorId : null;
        var audits = ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified &&
                entry.Entity is MenuItem or InventoryAdjustment or Payment or Refund or Reservation or StaffLogin)
            .Select(entry => new AuditLogEntry(Guid.NewGuid(), actor,
                entry.State == EntityState.Added ? "Created" : entry.Entity is Reservation reservation && entry.Property(nameof(Reservation.Status)).IsModified ? reservation.Status.ToString() : "Updated",
                entry.Entity.GetType().Name, Convert.ToString(entry.Property(entry.Metadata.FindPrimaryKey()!.Properties[0].Name).CurrentValue)!,
                string.Join(",", entry.Properties.Where(p => entry.State == EntityState.Added || p.IsModified)
                    .Select(p => p.Metadata.Name).Where(name => name != nameof(StaffLogin.PasswordHash))), DateTime.UtcNow))
            .ToList();
        AuditLogEntries.AddRange(audits);
        var entitiesWithEvents = ChangeTracker.Entries<Order>()
            .Where(entry => entry.Entity.DomainEvents.Count > 0)
            .Select(entry => entry.Entity)
            .ToList();

        if (entitiesWithEvents.Count > 0)
        {
            var outboxMessages = entitiesWithEvents
                .SelectMany(order => order.DomainEvents)
                .Select(@event => new OutboxMessage(
                    Guid.NewGuid(),
                    @event.GetType().Name,
                    JsonSerializer.Serialize(@event, @event.GetType(), JsonOptions),
                    @event.OccurredOnUtc))
                .ToList();

            await OutboxMessages.AddRangeAsync(outboxMessages, cancellationToken);
        }

        int result;
        try
        {
            result = await base.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            foreach (var audit in audits) Entry(audit).State = EntityState.Detached;
            throw;
        }

        foreach (var entity in entitiesWithEvents)
        {
            entity.ClearDomainEvents();
        }

        return result;
    }

    private static string Serialize<TValue>(TValue value) => JsonSerializer.Serialize(value, JsonOptions);

    private static Dictionary<Guid, int> DeserializeDictionary(string json)
        => JsonSerializer.Deserialize<Dictionary<Guid, int>>(json, JsonOptions) ?? new Dictionary<Guid, int>();

    private static List<OrderLine> DeserializeLines(string json)
        => JsonSerializer.Deserialize<List<OrderLine>>(json, JsonOptions) ?? new List<OrderLine>();
}
