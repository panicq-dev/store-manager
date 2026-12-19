using System.Security.Claims;

namespace StoreManager.Api.Auth;

public static class ClaimsPrincipalExtensions
{
    public static Guid? UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(AppClaims.UserId), out var id) ? id : null;

    public static string? DisplayName(this ClaimsPrincipal user) => user.FindFirstValue(AppClaims.Name);
}
