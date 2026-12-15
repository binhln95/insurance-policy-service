using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using PolicyService.Api.Auth;
using PolicyService.Api.GraphQL;
using PolicyService.Api.Middleware;
using PolicyService.Application;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Infrastructure;
using PolicyService.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure()
    .AddGraphQLApi(builder.Environment);

builder.Services.AddHealthChecks()
    .AddDbContextCheck<PolicyDbContext>("database", tags: ["ready"]);

// ---------------------------------------------------------------------------------------------------------
// Request context: tenant (from the token, or set explicitly by the event consumer), the signed-in user and the
// correlation id. One RequestTenantContext per scope serves both ITenantContext and ITenantScope.
// ---------------------------------------------------------------------------------------------------------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<RequestTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestTenantContext>());
builder.Services.AddScoped<ITenantScope>(sp => sp.GetRequiredService<RequestTenantContext>());
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// ---------------------------------------------------------------------------------------------------------
// Authentication: JWT bearer tokens issued by insurance-identity-service, checked locally (RS256 against Identity's
// JWKS, issuer, audience, expiry) with no call to Identity per request.
// ---------------------------------------------------------------------------------------------------------
builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// TEMPORARY: Auth:Disabled = true skips the token check (development only); see DevelopmentAuthenticationHandler.
var authDisabled = builder.Configuration.GetValue<bool>("Auth:Disabled");
if (authDisabled && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Auth:Disabled is allowed only in the Development environment.");
}

var authentication = builder.Services.AddAuthentication(
    authDisabled ? DevelopmentAuthenticationHandler.SchemeName : JwtBearerDefaults.AuthenticationScheme);

authentication.AddScheme<AuthenticationSchemeOptions, DevelopmentAuthenticationHandler>(DevelopmentAuthenticationHandler.SchemeName, null);

authentication
    .AddJwtBearer(o =>
    {
        var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()!;

        o.Authority = jwt.Authority;
        o.RequireHttpsMetadata = jwt.RequireHttpsMetadata;
        o.Audience = jwt.Audience;
        o.MapInboundClaims = false; // keep "sub", "tenant_id", "permission", "customer_id" as issued
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = IdentityClaims.Subject,
            RoleClaimType = IdentityClaims.Role,
        };
        // Only the reason is logged: never the token or the full exception.
        o.Events = new JwtBearerEvents
        {
            OnAuthenticationFailed = ctx =>
            {
                ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("PolicyService.Api.Auth.Jwt")
                    .LogWarning("JWT rejected: {Reason}", ctx.Exception.Message);
                return Task.CompletedTask;
            },
        };
    });

// One policy per permission; GraphQL operations require them with [Authorize(Policy = ...)].
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Permissions.All)
    {
        options.AddPolicy(permission, policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim(IdentityClaims.TenantId)
            .RequireClaim(IdentityClaims.Permission, permission));
    }
});

var app = builder.Build();

if (authDisabled)
{
    app.Logger.LogWarning("Auth:Disabled is on: tokens are NOT checked; every request has all policy permissions.");
}

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await app.Services.MigratePolicyDatabaseAsync();
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapGraphQL(); // POST /graphql; GET /graphql opens the Nitro IDE in a browser

// Liveness: the process is up. Readiness: it can also reach the database.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.Run();

// Exposed for WebApplicationFactory in integration tests.
public partial class Program;
