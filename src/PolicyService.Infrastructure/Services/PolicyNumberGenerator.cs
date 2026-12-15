using Microsoft.EntityFrameworkCore;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Infrastructure.Persistence;

namespace PolicyService.Infrastructure.Services;

/// <summary>Numbers from Postgres sequences: safe under concurrency, monotonic, and the year of issuance as a prefix.</summary>
internal sealed class PolicyNumberGenerator(PolicyDbContext db) : IPolicyNumberGenerator
{
    public async Task<string> NextPolicyNumberAsync(DateTime utcNow, CancellationToken cancellationToken) =>
        $"POL-{utcNow:yyyy}-{await NextAsync(PolicyDbContext.PolicyNumberSequence, cancellationToken):D6}";

    public async Task<string> NextEndorsementNumberAsync(DateTime utcNow, CancellationToken cancellationToken) =>
        $"END-{utcNow:yyyy}-{await NextAsync(PolicyDbContext.EndorsementNumberSequence, cancellationToken):D6}";

    private Task<long> NextAsync(string sequence, CancellationToken cancellationToken) =>
        // Sequence names are constants, never user input.
#pragma warning disable EF1002
        db.Database.SqlQueryRaw<long>($"SELECT nextval('{PolicyDbContext.Schema}.{sequence}') AS \"Value\"").SingleAsync(cancellationToken);
#pragma warning restore EF1002
}
