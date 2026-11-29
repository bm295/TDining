using Microsoft.EntityFrameworkCore;
using TDining.Api.Application.Ports.Out;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Infrastructure.Persistence;

public sealed class EfRestaurantManagementRepository(TDiningDbContext db) : IRestaurantManagementRepository
{
    public async Task AddMenuAsync(MenuItem item, CancellationToken ct) => await db.MenuItems.AddAsync(item, ct);
    public async Task AddInventoryAsync(InventoryItem item, CancellationToken ct) => await db.InventoryItems.AddAsync(item, ct);
    public async Task AddAdjustmentAsync(InventoryAdjustment adjustment, CancellationToken ct) => await db.InventoryAdjustments.AddAsync(adjustment, ct);
    public Task<Reservation?> GetReservationAsync(Guid id, CancellationToken ct) => db.Reservations.FirstOrDefaultAsync(x => x.Id == id, ct);
    public async Task AddRefundAsync(Refund refund, CancellationToken ct) => await db.Refunds.AddAsync(refund, ct);
    public async Task<IReadOnlyCollection<Refund>> ListRefundsAsync(Guid orderId, CancellationToken ct) => await db.Refunds.Where(x => x.OrderId == orderId).OrderBy(x => x.RefundedAtUtc).ToListAsync(ct);
    public async Task AddStaffAsync(StaffMember staff, CancellationToken ct) => await db.StaffMembers.AddAsync(staff, ct);
    public Task<StaffMember?> GetStaffAsync(Guid id, CancellationToken ct) => db.StaffMembers.FirstOrDefaultAsync(x => x.Id == id, ct);
    public async Task<IReadOnlyCollection<StaffMember>> ListStaffAsync(CancellationToken ct) => await db.StaffMembers.OrderBy(x => x.Name).ToListAsync(ct);
    public Task<StaffShift?> GetActiveShiftAsync(Guid staffId, CancellationToken ct) => db.StaffShifts.FirstOrDefaultAsync(x => x.StaffMemberId == staffId && x.ClockedOutAtUtc == null, ct);
    public async Task AddShiftAsync(StaffShift shift, CancellationToken ct) => await db.StaffShifts.AddAsync(shift, ct);
}
