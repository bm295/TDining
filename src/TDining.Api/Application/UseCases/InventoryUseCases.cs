using TDining.Api.Application.DTOs;
using TDining.Api.Application.Ports.In;
using TDining.Api.Application.Ports.Out;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.UseCases;

public sealed class InventoryUseCases(IInventoryRepository inventory, IRestaurantManagementRepository store, IUnitOfWork unitOfWork) : IInventoryUseCases
{
    public async Task<InventoryItemDto> CreateAsync(CreateInventoryItemCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Name) || command.Name.Trim().Length > 200) throw new InvalidOperationException("Inventory name is required and must be at most 200 characters.");
        if (string.IsNullOrWhiteSpace(command.Unit) || command.Unit.Trim().Length > 50) throw new InvalidOperationException("Unit is required and must be at most 50 characters.");
        if (command.Quantity < 0) throw new InvalidOperationException("Quantity cannot be negative.");
        var item = new InventoryItem(Guid.NewGuid(), command.Name.Trim(), command.Unit.Trim(), command.Quantity);
        await store.AddInventoryAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new(item.Id, item.Name, item.Unit, item.Quantity);
    }

    public async Task<InventoryAdjustment> AdjustAsync(Guid id, AdjustInventoryCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500) throw new InvalidOperationException("Reason is required and must be at most 500 characters.");
        var item = await inventory.GetByIdAsync(id, ct) ?? throw new InvalidOperationException("Inventory item not found.");
        item.Adjust(command.Amount);
        var adjustment = new InventoryAdjustment(Guid.NewGuid(), id, command.Amount, command.Reason.Trim(), DateTime.UtcNow);
        await store.AddAdjustmentAsync(adjustment, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return adjustment;
    }
}
