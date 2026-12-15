using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PolicyService.Application.Common.Exceptions;
using PolicyService.Application.Common.Interfaces;

namespace PolicyService.Infrastructure.Integrations;

/// <summary>The <c>Integrations:Underwriting</c> configuration section.</summary>
public sealed class UnderwritingOptions
{
    public const string SectionName = "Integrations:Underwriting";

    /// <summary>
    /// Underwriting's GraphQL endpoint, called directly (not through the gateway): <c>http://localhost:5004/graphql</c>
    /// locally, <c>http://underwriting:8080/graphql</c> on ECS. Not set: API issuance is refused (event issuance works).
    /// </summary>
    public string? GraphQLUrl { get; set; }

    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// Asks Underwriting, with the caller's own token, for the cases of the application and checks that the claimed
/// decision is the current decision of one of them, is an approval, and is for the same customer and product.
/// </summary>
internal sealed class UnderwritingVerifier(
    HttpClient http,
    IOptions<UnderwritingOptions> options,
    ICurrentUser user,
    ITenantContext tenant,
    ICorrelationContext correlation,
    ILogger<UnderwritingVerifier> logger)
    : IUnderwritingVerifier
{
    private const string Service = "underwriting";

    private const string CasesQuery = """
        query PolicyIssuanceCheck($applicationId: UUID!) {
          underwritingCases(filter: { applicationId: $applicationId }, pagination: { page: 1, pageSize: 50 }) {
            items { id customerId productId decision { id decisionType } }
          }
        }
        """;

    private static readonly HashSet<string> ApprovedTypes = ["APPROVED", "APPROVED_WITH_CONDITIONS"];

    public async Task VerifyApprovalAsync(UnderwritingApprovalClaim claim, CancellationToken cancellationToken)
    {
        var url = options.Value.GraphQLUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new IntegrationException(Service, "Underwriting is not configured (Integrations:Underwriting:GraphQLUrl): the decision cannot be verified.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new { query = CasesQuery, variables = new { applicationId = claim.ApplicationId } }),
        };
        if (user.AccessToken is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        // Identifies the tenant when Underwriting runs with development authentication; ignored with real tokens.
        if (tenant.TenantId is { } tenantId)
        {
            request.Headers.Add("X-Tenant-Id", tenantId.ToString());
        }

        request.Headers.Add("x-correlation-id", correlation.CorrelationId);

        JsonElement root;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
            using var response = await http.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();
            root = (await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token)).Clone();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Underwriting could not be reached to verify decision {DecisionId}.", claim.UnderwritingDecisionId);
            throw new IntegrationException(Service, "Underwriting could not be reached to verify the decision. Try again.", ex);
        }

        if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
        {
            var code = errors[0].TryGetProperty("extensions", out var ext) && ext.TryGetProperty("code", out var c) ? c.GetString() : null;
            logger.LogWarning("Underwriting refused the verification query: {Code}", code);
            throw code is "AUTH_NOT_AUTHORIZED" or "AUTH_NOT_AUTHENTICATED"
                ? new ForbiddenException("UNDERWRITING_ACCESS_DENIED", "The caller may not read the application's underwriting cases (needs underwriting:read).")
                : new IntegrationException(Service, "Underwriting returned an error while verifying the decision.");
        }

        var cases = root.GetProperty("data").GetProperty("underwritingCases").GetProperty("items").EnumerateArray().ToList();
        var match = cases.FirstOrDefault(c =>
            c.TryGetProperty("decision", out var d) && d.ValueKind == JsonValueKind.Object
            && Guid.TryParse(d.GetProperty("id").GetString(), out var id) && id == claim.UnderwritingDecisionId);

        if (match.ValueKind == JsonValueKind.Undefined)
        {
            throw new ConflictException("policy.underwriting_decision_not_found",
                "The underwriting decision is not the current decision of any underwriting case of this application.");
        }

        var decisionType = match.GetProperty("decision").GetProperty("decisionType").GetString();
        if (decisionType is null || !ApprovedTypes.Contains(decisionType))
        {
            throw new ConflictException("policy.underwriting_not_approved", $"The underwriting decision is {decisionType}, not an approval.");
        }

        if (match.GetProperty("customerId").GetGuid() != claim.CustomerId || match.GetProperty("productId").GetGuid() != claim.ProductId)
        {
            throw new ConflictException("policy.underwriting_mismatch", "The underwriting case is for another customer or product.");
        }
    }
}
