using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record AuthStatusResponse(bool NeedsSetup, string StoreName, string ApiVersion);

public sealed record SetupRequest(string StoreName, string AdminName, string Username, string Password);

public sealed record LoginRequest(string Username, string Password);

public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, UserDto User);

public sealed record UserDto(Guid Id, string Name, string Username, UserRole Role, bool Active, DateTimeOffset? LastLoginAt);

public sealed record UserUpsertRequest(string Name, string Username, UserRole Role, bool Active, string? Password);

public sealed record ChangePasswordRequest(string? CurrentPassword, string NewPassword);
