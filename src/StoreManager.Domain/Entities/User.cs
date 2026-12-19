using StoreManager.Domain.Common;
using StoreManager.Domain.Enums;

namespace StoreManager.Domain.Entities;

public class User : Entity
{
    public required string Name { get; set; }
    public required string Username { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Atendente;
    public bool Active { get; set; } = true;
    public DateTimeOffset? LastLoginAt { get; set; }
}
