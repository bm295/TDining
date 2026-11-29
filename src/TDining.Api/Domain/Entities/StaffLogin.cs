namespace TDining.Api.Domain.Entities;

public sealed class StaffLogin(Guid staffMemberId, string username, string passwordHash, StaffRole role)
{
    public Guid StaffMemberId { get; private set; } = staffMemberId;
    public string Username { get; private set; } = username;
    public string NormalizedUsername { get; private set; } = username.ToUpperInvariant();
    public string PasswordHash { get; private set; } = passwordHash;
    public StaffRole Role { get; private set; } = role;
    public string SessionStamp { get; private set; } = Guid.NewGuid().ToString("N");
    public void InvalidateSessions() => SessionStamp = Guid.NewGuid().ToString("N");
}
