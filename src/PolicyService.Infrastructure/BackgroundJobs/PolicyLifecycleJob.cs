using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PolicyService.Application;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Features.Policies;
using PolicyService.Domain.Policies;
using PolicyService.Infrastructure.Persistence;

namespace PolicyService.Infrastructure.BackgroundJobs;

/// <summary>
/// Business document 12: PolicyActivationJob, PolicyExpirationJob and PolicyLapseJob in one loop. Every
/// <c>Policy:Lifecycle:IntervalMinutes</c> it finds, across tenants, the policies whose time-based transition is due and
/// applies each in its own transaction, in its tenant's scope.
/// </summary>
/// <remarks>
/// Retry-safe and safe with several instances: the aggregate only transitions when the transition is still due, and
/// its version column makes a concurrent second attempt fail instead of applying twice (it is skipped and logged).
/// Dates are business dates (<see cref="IBusinessCalendar"/>): a policy expires once its expiration date has fully passed.
/// </remarks>
internal sealed class PolicyLifecycleJob(
    IServiceScopeFactory scopeFactory,
    IBusinessCalendar calendar,
    IDateTimeProvider clock,
    IOptions<PolicyServiceOptions> options,
    ILogger<PolicyLifecycleJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lifecycle = options.Value.Lifecycle;
        if (!lifecycle.Enabled)
        {
            logger.LogInformation("Policy lifecycle job disabled (Policy:Lifecycle:Enabled = false).");
            return;
        }

        logger.LogInformation("Policy lifecycle job started: every {Interval} min, business time zone {Zone}.",
            lifecycle.IntervalMinutes, options.Value.BusinessTimeZone);

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, lifecycle.IntervalMinutes)));
        try
        {
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Policy lifecycle run failed; retrying at the next interval.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    /// <returns>How many policies changed status.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var lifecycle = options.Value.Lifecycle;
        var today = calendar.Today;
        var lapseBefore = clock.UtcNow.AddDays(-lifecycle.LapseAfterSuspendedDays);

        List<(Guid Id, Guid TenantId)> due;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PolicyDbContext>();
            // Across tenants on purpose: the job is system work, each policy is then handled in its own tenant's scope.
            due = (await db.Policies.IgnoreQueryFilters().AsNoTracking()
                    .Where(p =>
                        (p.Status == PolicyStatus.PendingActivation && p.EffectiveDate <= today && p.ExpirationDate >= today)
                        || (p.Status == PolicyStatus.Active && p.ExpirationDate < today)
                        || (p.Status == PolicyStatus.Suspended && (p.SuspendedAt <= lapseBefore || p.ExpirationDate < today)))
                    .OrderBy(p => p.ExpirationDate)
                    .Take(lifecycle.BatchSize)
                    .Select(p => new { p.Id, p.TenantId })
                    .ToListAsync(cancellationToken))
                .Select(p => (p.Id.Value, p.TenantId))
                .ToList();
        }

        var changed = 0;
        foreach (var (id, tenantId) in due)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantScope>().Use(tenantId);
                scope.ServiceProvider.GetRequiredService<ICorrelationContext>().Set($"policy-lifecycle-{today:yyyyMMdd}", causationId: null);
                var applied = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ApplyScheduledTransitionCommand(id), cancellationToken);
                if (applied is not null)
                {
                    changed++;
                    logger.LogInformation("Policy {PolicyId}: {Action} by the lifecycle job.", id, applied);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Policy {PolicyId}: scheduled transition failed; retried at the next run.", id);
            }
        }

        if (due.Count > 0)
        {
            logger.LogInformation("Policy lifecycle run on {Today}: {Changed} of {Due} due policies changed.", today, changed, due.Count);
        }

        return changed;
    }
}
