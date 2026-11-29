namespace TDining.Api.Domain.Entities;

// A receipt is a read-only view of the order and its recorded money movements.
public sealed record Receipt(Guid OrderId, string TableCode, string CustomerName, DateTime CreatedAtUtc,
    string Status, decimal TotalAmountVnd, decimal PaidAmountVnd, decimal RefundedAmountVnd,
    IReadOnlyCollection<OrderLine> Lines, IReadOnlyCollection<Payment> Payments, IReadOnlyCollection<Refund> Refunds);
