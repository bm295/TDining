using TDining.Api.Application.DTOs;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.Ports.In;

public interface IStaffUseCases
{
    Task<StaffMember> CreateAsync(CreateStaffMemberCommand command, CancellationToken ct);
    Task<IReadOnlyCollection<StaffMember>> ListAsync(CancellationToken ct);
    Task<StaffShift> ClockInAsync(Guid id, CancellationToken ct);
    Task<StaffShift> ClockOutAsync(Guid id, CancellationToken ct);
}
