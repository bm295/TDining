using TDining.Api.Application.Common;
using TDining.Api.Application.DTOs;

namespace TDining.Api.Application.Validation;

public sealed class ProcessPaymentCommandValidator
{
    public void Validate(ProcessPaymentCommand command)
    {
        if (command.AmountVnd <= 0)
            throw new ValidationException(new() { ["amountVnd"] = ["Payment amount must be greater than zero."] });
    }
}
