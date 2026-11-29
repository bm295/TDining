using TDining.Api.Application.DTOs;
using TDining.Api.Application.Ports.Out;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.UseCases;

public sealed class RestaurantWorkflowUseCases(IRestaurantManagementRepository store, IOrderRepository orders,
    ITableRepository tables, IUnitOfWork unitOfWork)
{
    public async Task<OrderDto> CancelOrderAsync(Guid id, CancellationToken ct)
    {
        var order = await orders.GetByIdAsync(id, ct) ?? throw new InvalidOperationException("Order not found.");
        order.Cancel();
        var table = await tables.GetByCodeAsync(order.TableCode, ct);
        table?.UpdateStatus(TableStatus.Cleaning);
        await unitOfWork.SaveChangesAsync(ct);
        return OrderUseCases.ToDto(order);
    }

    public async Task<Refund> RefundAsync(Guid id, RefundOrderCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500) throw new InvalidOperationException("Reason is required and must be at most 500 characters.");
        var order = await orders.GetByIdAsync(id, ct) ?? throw new InvalidOperationException("Order not found.");
        order.ApplyRefund(command.AmountVnd);
        var refund = new Refund(Guid.NewGuid(), id, command.AmountVnd, command.Reason.Trim(), DateTime.UtcNow);
        await store.AddRefundAsync(refund, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return refund;
    }

    public async Task<ReservationDto> CancelReservationAsync(Guid id, CancellationToken ct)
    {
        var reservation = await store.GetReservationAsync(id, ct) ?? throw new InvalidOperationException("Reservation not found.");
        reservation.Cancel();
        await unitOfWork.SaveChangesAsync(ct);
        return ReservationDto(reservation);
    }

    public async Task<SeatReservationResult> SeatAsync(Guid id, SeatReservationCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.TableCode)) throw new InvalidOperationException("Table code is required.");
        var reservation = await store.GetReservationAsync(id, ct) ?? throw new InvalidOperationException("Reservation not found.");
        var table = await tables.GetByCodeAsync(command.TableCode, ct) ?? throw new InvalidOperationException("Table not found.");
        if (table.Status != TableStatus.Available) throw new InvalidOperationException("Table is not available.");
        if (table.Seats < reservation.GuestCount) throw new InvalidOperationException("Table does not have enough seats.");
        reservation.Seat();
        table.UpdateStatus(TableStatus.Occupied);
        var order = new Order(Guid.NewGuid(), table.Code, reservation.CustomerName, DateTime.UtcNow, reservation.Id);
        order.RecordCreatedEvent();
        await orders.AddAsync(order, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new(ReservationDto(reservation), OrderUseCases.ToDto(order));
    }

    private static ReservationDto ReservationDto(Reservation r) => new(r.Id, r.CustomerName, r.PhoneNumber, r.GuestCount, r.BookingTimeUtc, r.Status.ToString(), r.Note);
}
