using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace PolicyService.Api.Auth;

/// <summary>
/// TEMPORARY, development only (Auth:Disabled = true): no token is checked. Every request is signed in as a dev user
/// with every policy permission, in the tenant from the <c>X-Tenant-Id</c> header, or else Auth:DevTenantId.
/// Send <c>X-Customer-Id</c> to act as that customer: only their policies are visible. Send <c>X-User-Id</c> to act as another user (e.g. a second approver).
/// Program.cs refuses to start with it outside the Development environment.
/// </summary>
internal sealed class DevelopmentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Development";
    public const string TenantHeader = "X-Tenant-Id";
    public const string CustomerHeader = "X-Customer-Id";
    public const string UserHeader = "X-User-Id";
    public static readonly Guid DefaultTenantId = Guid.Parse("00000000-0000-0000-0000-00000000d001");
    private static readonly Guid DevUserId = Guid.Parse("00000000-0000-0000-0000-0000000000de");

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var tenantId = Guid.TryParse(Request.Headers[TenantHeader], out var fromHeader)
            ? fromHeader
            : configuration.GetValue<Guid?>("Auth:DevTenantId") ?? DefaultTenantId;

        var claims = new List<Claim>
        {
            new(IdentityClaims.Subject, Guid.TryParse(Request.Headers[UserHeader], out var user) ? user.ToString() : DevUserId.ToString()),
            new(IdentityClaims.TenantId, tenantId.ToString()),
            new(IdentityClaims.Role, "DEV"),
        };
        if (Guid.TryParse(Request.Headers[CustomerHeader], out var customerId))
        {
            claims.Add(new Claim(IdentityClaims.CustomerId, customerId.ToString()));
        }

        claims.AddRange(Permissions.All.Select(p => new Claim(IdentityClaims.Permission, p)));

        var identity = new ClaimsIdentity(claims, SchemeName, IdentityClaims.Subject, IdentityClaims.Role);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
