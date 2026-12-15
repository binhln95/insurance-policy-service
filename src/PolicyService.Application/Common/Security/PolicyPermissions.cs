namespace PolicyService.Application.Common.Security;

/// <summary>
/// Permission codes that guard this service (business document 13), in the platform's <c>resource:action</c> form.
/// All but <see cref="Approve"/> are already in Identity's RBAC catalog; <c>policy:approve</c> must be added there
/// (and granted to Policy Managers) before real tokens can approve or reject endorsements.
/// </summary>
public static class PolicyPermissions
{
    /// <summary>View policies, history, documents, endorsements and renewals. Customer tokens only see their own.</summary>
    public const string Read = "policy:read";

    /// <summary>Issue a policy (issuePolicy) and issue the renewal policy (approveRenewal).</summary>
    public const string Issue = "policy:issue";

    /// <summary>Lifecycle operations: activate (and record payment), suspend, reinstate, register documents.</summary>
    public const string Update = "policy:update";

    public const string Cancel = "policy:cancel";

    /// <summary>Request an endorsement.</summary>
    public const string Endorse = "policy:endorse";

    /// <summary>Approve or reject an endorsement (Policy Manager). New: not yet in Identity's catalog.</summary>
    public const string Approve = "policy:approve";

    /// <summary>Offer or decline a renewal.</summary>
    public const string Renew = "policy:renew";

    public static readonly IReadOnlyList<string> All = [Read, Issue, Update, Cancel, Endorse, Approve, Renew];
}
