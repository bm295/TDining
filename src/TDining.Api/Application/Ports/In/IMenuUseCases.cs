using TDining.Api.Application.DTOs;

namespace TDining.Api.Application.Ports.In;

public interface IMenuUseCases
{
    Task<MenuItemDto> CreateAsync(CreateMenuItemCommand command, CancellationToken ct);
    Task<MenuItemDto> UpdateAsync(Guid id, UpdateMenuItemCommand command, CancellationToken ct);
    Task<MenuItemDto> SetAvailabilityAsync(Guid id, bool available, CancellationToken ct);
}
