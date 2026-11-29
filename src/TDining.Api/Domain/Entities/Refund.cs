namespace TDining.Api.Domain.Entities;

public sealed class Refund(Guid id, Guid orderId, decimal amountVnd, string reason, DateTime refundedAtUtc)
{
    public Guid Id { get; private set; } = id;
    public Guid OrderId { get; private set; } = orderId;
    public decimal AmountVnd { get; private set; } = amountVnd;
    public string Reason { get; private set; } = reason;
    public DateTime RefundedAtUtc { get; private set; } = refundedAtUtc;
}
