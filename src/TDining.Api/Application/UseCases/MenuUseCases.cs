using TDining.Api.Application.DTOs;
using TDining.Api.Application.Ports.In;
using TDining.Api.Application.Ports.Out;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.UseCases;

public sealed class MenuUseCases(IMenuRepository menu, IInventoryRepository inventory, IRestaurantManagementRepository store, IUnitOfWork unitOfWork) : IMenuUseCases
{
    public async Task<MenuItemDto> CreateAsync(CreateMenuItemCommand command, CancellationToken ct)
    {
        var recipe = await ValidateAsync(command.Name, command.Category, command.PriceVnd, command.Recipe, ct);
        var item = new MenuItem(Guid.NewGuid(), command.Name.Trim(), command.Category.Trim(), command.PriceVnd, command.IsAvailable, recipe);
        await store.AddMenuAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<MenuItemDto> UpdateAsync(Guid id, UpdateMenuItemCommand command, CancellationToken ct)
    {
        var recipe = await ValidateAsync(command.Name, command.Category, command.PriceVnd, command.Recipe, ct);
        var item = await menu.GetByIdAsync(id, ct) ?? throw new InvalidOperationException("Menu item not found.");
        item.Update(command.Name.Trim(), command.Category.Trim(), command.PriceVnd, recipe);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<MenuItemDto> SetAvailabilityAsync(Guid id, bool available, CancellationToken ct)
    {
        var item = await menu.GetByIdAsync(id, ct) ?? throw new InvalidOperationException("Menu item not found.");
        item.SetAvailability(available);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(item);
    }

    private async Task<Dictionary<Guid, int>> ValidateAsync(string name, string category, decimal price, Dictionary<Guid, int>? recipe, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200) throw new InvalidOperationException("Menu name is required and must be at most 200 characters.");
        if (string.IsNullOrWhiteSpace(category) || category.Trim().Length > 100) throw new InvalidOperationException("Category is required and must be at most 100 characters.");
        if (price <= 0) throw new InvalidOperationException("Price must be greater than zero.");
        recipe ??= [];
        foreach (var (id, quantity) in recipe)
        {
            if (quantity <= 0) throw new InvalidOperationException("Recipe quantities must be greater than zero.");
            if (await inventory.GetByIdAsync(id, ct) is null) throw new InvalidOperationException($"Inventory item '{id}' not found.");
        }
        return new Dictionary<Guid, int>(recipe);
    }

    private static MenuItemDto ToDto(MenuItem item) => new(item.Id, item.Name, item.Category, item.PriceVnd, item.IsAvailable);
}
