using TDining.Api.Application.DTOs;
using TDining.Api.Application.Ports.In;
using TDining.Api.Application.Ports.Out;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.UseCases;

public sealed class StaffUseCases(IRestaurantManagementRepository store, IUnitOfWork unitOfWork) : IStaffUseCases
{
    public async Task<StaffMember> CreateAsync(CreateStaffMemberCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Name) || command.Name.Trim().Length > 200) throw new InvalidOperationException("Staff name is required and must be at most 200 characters.");
        var staff = new StaffMember(Guid.NewGuid(), command.Name.Trim());
        await store.AddStaffAsync(staff, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return staff;
    }

    public Task<IReadOnlyCollection<StaffMember>> ListAsync(CancellationToken ct) => store.ListStaffAsync(ct);

    public async Task<StaffShift> ClockInAsync(Guid id, CancellationToken ct)
    {
        if (await store.GetStaffAsync(id, ct) is null) throw new InvalidOperationException("Staff member not found.");
        if (await store.GetActiveShiftAsync(id, ct) is not null) throw new InvalidOperationException("Staff member is already clocked in.");
        var shift = new StaffShift(Guid.NewGuid(), id, DateTime.UtcNow);
        await store.AddShiftAsync(shift, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return shift;
    }

    public async Task<StaffShift> ClockOutAsync(Guid id, CancellationToken ct)
    {
        var shift = await store.GetActiveShiftAsync(id, ct) ?? throw new InvalidOperationException("No active shift found.");
        shift.ClockOut(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        return shift;
    }
}
