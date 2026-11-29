namespace TDining.Api.Domain.Entities;

public sealed class StaffShift(Guid id, Guid staffMemberId, DateTime clockedInAtUtc)
{
    public Guid Id { get; private set; } = id;
    public Guid StaffMemberId { get; private set; } = staffMemberId;
    public DateTime ClockedInAtUtc { get; private set; } = clockedInAtUtc;
    public DateTime? ClockedOutAtUtc { get; private set; }

    public void ClockOut(DateTime timeUtc)
    {
        if (ClockedOutAtUtc.HasValue) throw new InvalidOperationException("Shift is already closed.");
        ClockedOutAtUtc = timeUtc;
    }
}
