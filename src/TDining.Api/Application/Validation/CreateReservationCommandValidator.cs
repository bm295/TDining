using TDining.Api.Application.Common;
using TDining.Api.Application.DTOs;

namespace TDining.Api.Application.Validation;

public sealed class CreateReservationCommandValidator
{
    public void Validate(CreateReservationCommand command)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(command.CustomerName)) errors["customerName"] = ["Customer name is required."];
        else if (command.CustomerName.Trim().Length > 200) errors["customerName"] = ["Customer name must be at most 200 characters."];
        if (string.IsNullOrWhiteSpace(command.PhoneNumber)) errors["phoneNumber"] = ["Phone number is required."];
        else if (command.PhoneNumber.Trim().Length > 50) errors["phoneNumber"] = ["Phone number must be at most 50 characters."];
        if (command.GuestCount is < 1 or > 70) errors["guestCount"] = ["Guest count must be between 1 and 70."];
        var bookingUtc = command.BookingTimeUtc.Kind == DateTimeKind.Local ? command.BookingTimeUtc.ToUniversalTime() : DateTime.SpecifyKind(command.BookingTimeUtc, DateTimeKind.Utc);
        if (bookingUtc <= DateTime.UtcNow) errors["bookingTimeUtc"] = ["Booking time must be in the future."];
        if (errors.Count > 0) throw new ValidationException(errors);
    }
}
