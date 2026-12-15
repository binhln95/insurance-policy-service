using PolicyService.Application.Common.Security;

namespace PolicyService.Api.Auth;

/// <summary>
/// Permission codes that guard this service's operations. Each is also the name of an authorization policy requiring
/// that <c>permission</c> claim.
/// </summary>
public static class Permissions
{
    public const string Read = PolicyPermissions.Read;
    public const string Issue = PolicyPermissions.Issue;
    public const string Update = PolicyPermissions.Update;
    public const string Cancel = PolicyPermissions.Cancel;
    public const string Endorse = PolicyPermissions.Endorse;
    public const string Approve = PolicyPermissions.Approve;
    public const string Renew = PolicyPermissions.Renew;

    public static IReadOnlyList<string> All => PolicyPermissions.All;
}
