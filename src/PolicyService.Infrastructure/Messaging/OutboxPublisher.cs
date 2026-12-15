using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Infrastructure.Persistence;
using PolicyService.Infrastructure.Persistence.Outbox;

namespace PolicyService.Infrastructure.Messaging;

/// <summary>Sends one outbox message to the message broker. Must throw if the broker did not accept it.</summary>
public interface IEventPublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Publishes to the policy SNS topic. Each consumer subscribes its own SQS queue and filters on the
/// <c>eventType</c> message attribute (e.g. Payment: PolicyIssued, PolicyCancelled).
/// The message body is the <see cref="EventEnvelope"/> JSON.
/// </summary>
internal sealed class SnsEventPublisher(IAmazonSimpleNotificationService sns, IOptions<MessagingOptions> options) : IEventPublisher
{
    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var request = new PublishRequest
        {
            TopicArn = options.Value.Sns.TopicArn,
            Message = message.Payload,
            MessageAttributes = new Dictionary<string, MessageAttributeValue>
            {
                ["eventType"] = new() { DataType = "String", StringValue = message.Type },
                ["eventId"] = new() { DataType = "String", StringValue = message.Id.ToString() },
                ["source"] = new() { DataType = "String", StringValue = EventEnvelope.Source },
                ["schemaVersion"] = new() { DataType = "Number", StringValue = EventEnvelope.SchemaVersion.ToString() },
            },
        };

        await sns.PublishAsync(request, cancellationToken);
    }
}

/// <summary>Stand-in when no topic is configured: the event is logged and marked as published.</summary>
internal sealed class LoggingEventPublisher(ILogger<LoggingEventPublisher> logger) : IEventPublisher
{
    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Event {EventType} {EventId} (no SNS topic configured): {Payload}", message.Type, message.Id, message.Payload);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Relays the transactional outbox to the broker: polls unprocessed messages, oldest first, publishes them and marks
/// them processed. Rows are locked with <c>FOR UPDATE SKIP LOCKED</c>, so several instances can run side by side.
/// Delivery is at-least-once: a crash between publishing and marking sends the message again.
/// </summary>
internal sealed class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    IEventPublisher publisher,
    IOptions<MessagingOptions> options,
    ILogger<OutboxPublisher> logger)
    : BackgroundService
{
    private const int ErrorMaxLength = 2000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var outbox = options.Value.Outbox;
        if (!outbox.Enabled)
        {
            logger.LogInformation("Outbox publisher disabled (Messaging:Outbox:Enabled = false).");
            return;
        }

        logger.LogInformation("Outbox publisher started: every {Interval}s, to {Target}.",
            outbox.PollIntervalSeconds, options.Value.Sns.TopicArn ?? "the log (no SNS topic configured)");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, outbox.PollIntervalSeconds)));
        try
        {
            do
            {
                try
                {
                    // Keep going while full batches publish cleanly; otherwise wait for the next tick.
                    while (await PublishBatchAsync(outbox, stoppingToken) == outbox.BatchSize)
                    {
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Outbox publishing failed; retrying in {Interval}s.", outbox.PollIntervalSeconds);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    /// <returns>How many messages were published successfully.</returns>
    internal async Task<int> PublishBatchAsync(OutboxOptions outbox, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PolicyDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var batch = await db.OutboxMessages
            .FromSql($"""
                SELECT * FROM policy.outbox_messages
                WHERE processed_at IS NULL AND attempt_count < {outbox.MaxAttempts}
                ORDER BY occurred_at, id
                LIMIT {outbox.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var published = 0;
        foreach (var message in batch)
        {
            try
            {
                await publisher.PublishAsync(message, cancellationToken);
                message.ProcessedAt = clock.UtcNow;
                message.LastError = null;
                published++;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                message.AttemptCount++;
                message.LastError = ex.Message.Length > ErrorMaxLength ? ex.Message[..ErrorMaxLength] : ex.Message;
                logger.LogWarning(ex, "Publishing {EventType} {EventId} failed (attempt {Attempt}).", message.Type, message.Id, message.AttemptCount);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (published > 0)
        {
            logger.LogInformation("Published {Count} outbox message(s).", published);
        }

        return published;
    }
}
