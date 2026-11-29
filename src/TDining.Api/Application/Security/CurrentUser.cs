using System.Security.Claims;
using TDining.Api.Domain.Entities;

namespace TDining.Api.Application.Security;

public sealed class CurrentUser(IHttpContextAccessor accessor)
{
    public Guid? StaffId => Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public bool CanViewCustomerPhones => accessor.HttpContext?.User.IsInRole(nameof(StaffRole.Admin)) == true
        || accessor.HttpContext?.User.IsInRole(nameof(StaffRole.Manager)) == true
        || accessor.HttpContext?.User.IsInRole(nameof(StaffRole.Server)) == true;
}
