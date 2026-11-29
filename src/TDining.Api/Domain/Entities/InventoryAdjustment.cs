namespace TDining.Api.Domain.Entities;

public sealed class InventoryAdjustment(Guid id, Guid inventoryItemId, decimal amount, string reason, DateTime createdAtUtc)
{
    public Guid Id { get; private set; } = id;
    public Guid InventoryItemId { get; private set; } = inventoryItemId;
    public decimal Amount { get; private set; } = amount;
    public string Reason { get; private set; } = reason;
    public DateTime CreatedAtUtc { get; private set; } = createdAtUtc;
}
