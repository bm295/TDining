using TDining.Api.Application.Ports.Out;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.UseCases;

public sealed class ReceiptUseCases(IOrderRepository orders, IPaymentRepository payments, IRestaurantManagementRepository store)
{
    public async Task<Receipt?> GetAsync(Guid id, CancellationToken ct)
    {
        var order = await orders.GetByIdAsync(id, ct);
        if (order is null) return null;
        var recordedPayments = await payments.ListByOrderAsync(id, ct);
        var refunds = await store.ListRefundsAsync(id, ct);
        return new Receipt(order.Id, order.TableCode, order.CustomerName, order.CreatedAtUtc, order.Status.ToString(), order.TotalAmountVnd,
            order.PaidAmountVnd, order.RefundedAmountVnd, order.Lines, recordedPayments, refunds);
    }
}
