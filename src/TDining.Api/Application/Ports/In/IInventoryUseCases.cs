using TDining.Api.Application.DTOs;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.Ports.In;

public interface IInventoryUseCases
{
    Task<InventoryItemDto> CreateAsync(CreateInventoryItemCommand command, CancellationToken ct);
    Task<InventoryAdjustment> AdjustAsync(Guid id, AdjustInventoryCommand command, CancellationToken ct);
}
