namespace TDining.Api.Domain.Entities;

public sealed class StaffMember(Guid id, string name)
{
    public Guid Id { get; private set; } = id;
    public string Name { get; private set; } = name;
}
