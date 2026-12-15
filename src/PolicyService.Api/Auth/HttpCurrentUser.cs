using PolicyService.Application.Common.Interfaces;

namespace PolicyService.Api.Auth;

/// <summary>The caller, from the claims of the validated access token.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId => accessor.HttpContext?.User.FindFirst(IdentityClaims.Subject)?.Value;

    public Guid? CustomerId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(IdentityClaims.CustomerId)?.Value, out var id) ? id : null;

    public string? AccessToken
    {
        get
        {
            var header = accessor.HttpContext?.Request.Headers.Authorization.ToString();
            return header is { Length: > 7 } && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : null;
        }
    }

    public bool HasPermission(string permission) =>
        accessor.HttpContext?.User.HasClaim(IdentityClaims.Permission, permission) ?? false;
}
