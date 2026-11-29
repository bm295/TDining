using TDining.Api.Application.Common;
using TDining.Api.Application.DTOs;
using TDining.Api.Application.Validation;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Tests.Application.UseCases;

public sealed class CommandValidationTests
{
    [Fact]
    public void CreateOrder_RejectsMissingFieldsAndInvalidLines()
    {
        var validator = new CreateOrderCommandValidator();
        var ex = Assert.Throws<ValidationException>(() => validator.Validate(new CreateOrderCommand(" ", " ", [new(Guid.NewGuid(), 0)])));
        Assert.Contains("tableCode", ex.Errors.Keys);
        Assert.Contains("customerName", ex.Errors.Keys);
        Assert.Contains("items[0].quantity", ex.Errors.Keys);
        Assert.Contains("items", Assert.Throws<ValidationException>(() => validator.Validate(new CreateOrderCommand("T1", "Linh", null!))).Errors.Keys);
        Assert.Throws<ValidationException>(() => validator.Validate(new CreateOrderCommand(new string('T', 21), new string('A', 201), [])));
        validator.Validate(new CreateOrderCommand(new string('T', 20), new string('A', 200), [new(Guid.NewGuid(), 1)]));
    }

    [Fact]
    public void Payment_RejectsNonPositiveAmounts()
    {
        var validator = new ProcessPaymentCommandValidator();
        Assert.Throws<ValidationException>(() => validator.Validate(new ProcessPaymentCommand(0, PaymentMethod.Cash)));
        Assert.Throws<ValidationException>(() => validator.Validate(new ProcessPaymentCommand(-1, PaymentMethod.Cash)));
        validator.Validate(new ProcessPaymentCommand(1, PaymentMethod.Cash));
    }

    [Fact]
    public void Reservation_ValidatesRequiredFieldsLimitsAndFutureTime()
    {
        var validator = new CreateReservationCommandValidator();
        var ex = Assert.Throws<ValidationException>(() => validator.Validate(new CreateReservationCommand(" ", null!, 0, DateTime.UtcNow.AddMinutes(-1), null)));
        Assert.Equal(new[] { "bookingTimeUtc", "customerName", "guestCount", "phoneNumber" }, ex.Errors.Keys.OrderBy(x => x).ToArray());
        ex = Assert.Throws<ValidationException>(() => validator.Validate(new CreateReservationCommand(new string('A', 201), new string('1', 51), 71, DateTime.UtcNow.AddDays(1), null)));
        Assert.Equal(3, ex.Errors.Count);
        validator.Validate(new CreateReservationCommand(new string('A', 200), new string('1', 50), 70, DateTime.UtcNow.AddDays(1), null));
        validator.Validate(new CreateReservationCommand("A", "1", 1, DateTime.UtcNow.AddDays(1), null));
    }
}
