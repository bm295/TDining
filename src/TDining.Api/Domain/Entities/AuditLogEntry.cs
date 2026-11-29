namespace TDining.Api.Domain.Entities;

public sealed class AuditLogEntry(Guid id, Guid? actorStaffId, string action, string entityType, string entityId, string changedFields, DateTime occurredAtUtc)
{
    public Guid Id { get; private set; } = id;
    public Guid? ActorStaffId { get; private set; } = actorStaffId;
    public string Action { get; private set; } = action;
    public string EntityType { get; private set; } = entityType;
    public string EntityId { get; private set; } = entityId;
    public string ChangedFields { get; private set; } = changedFields;
    public DateTime OccurredAtUtc { get; private set; } = occurredAtUtc;
}
