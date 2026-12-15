using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PolicyService.IntegrationTests.Api;

internal sealed class GraphQLClient(HttpClient http, string? accessToken = null, Guid? customerId = null, Guid? tenantId = null, Guid? userId = null)
{
    public async Task<GraphQLResult> SendAsync(string query, object? variables = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/graphql")
        {
            Content = JsonContent.Create(new { query, variables }),
        };
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        // Development authentication (Auth:Disabled): act as a customer / in another tenant.
        if (customerId is not null)
        {
            request.Headers.Add("X-Customer-Id", customerId.ToString());
        }

        if (tenantId is not null)
        {
            request.Headers.Add("X-Tenant-Id", tenantId.ToString());
        }

        if (userId is not null)
        {
            request.Headers.Add("X-User-Id", userId.ToString());
        }

        using var response = await http.SendAsync(request);
        return new GraphQLResult(JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone());
    }
}

internal sealed record GraphQLResult(JsonElement Root)
{
    public JsonElement Data(string field) =>
        Root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
            ? data.GetProperty(field)
            : throw new InvalidOperationException("No data: " + Root);

    public bool HasErrors => Root.TryGetProperty("errors", out var e) && e.GetArrayLength() > 0;

    public string? ErrorCode => Extension("code");

    public string? Extension(string name) =>
        Root.TryGetProperty("errors", out var errors) && errors.GetArrayLength() > 0
        && errors[0].TryGetProperty("extensions", out var ext) && ext.TryGetProperty(name, out var value)
            ? value.ToString()
            : null;

    public override string ToString() => Root.ToString();
}
