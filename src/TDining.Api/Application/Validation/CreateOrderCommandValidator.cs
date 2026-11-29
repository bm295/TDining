using TDining.Api.Application.Common;
using TDining.Api.Application.DTOs;

namespace TDining.Api.Application.Validation;

public sealed class CreateOrderCommandValidator
{
    public void Validate(CreateOrderCommand command)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(command.TableCode)) errors["tableCode"] = ["Table code is required."];
        else if (command.TableCode.Trim().Length > 20) errors["tableCode"] = ["Table code must be at most 20 characters."];
        if (string.IsNullOrWhiteSpace(command.CustomerName)) errors["customerName"] = ["Customer name is required."];
        else if (command.CustomerName.Trim().Length > 200) errors["customerName"] = ["Customer name must be at most 200 characters."];
        if (command.Items is null || command.Items.Count == 0) errors["items"] = ["At least one item is required."];
        else
        {
            for (var i = 0; i < command.Items.Count; i++)
            {
                if (command.Items[i] is null) errors[$"items[{i}]"] = ["An order line is required."];
                else if (command.Items[i].Quantity <= 0) errors[$"items[{i}].quantity"] = ["Quantity must be greater than zero."];
            }
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }
}
