using Amazon;
using Amazon.Runtime;

namespace PolicyService.Infrastructure.Messaging;

/// <summary>The <c>Messaging</c> configuration section.</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    public AwsOptions Aws { get; set; } = new();

    public OutboxOptions Outbox { get; set; } = new();

    public SnsOptions Sns { get; set; } = new();

    public SqsOptions Sqs { get; set; } = new();
}

public sealed class AwsOptions
{
    /// <summary>AWS region, e.g. ap-southeast-1. Default: the SDK's own resolution (AWS_REGION...).</summary>
    public string? Region { get; set; }

    /// <summary>Endpoint override for SNS and SQS, e.g. LocalStack's <c>http://localstack:4566</c>. Not set on AWS.</summary>
    public string? ServiceUrl { get; set; }

    internal void Apply(ClientConfig config)
    {
        if (!string.IsNullOrWhiteSpace(ServiceUrl))
        {
            config.ServiceURL = ServiceUrl;
            config.AuthenticationRegion = Region ?? "us-east-1";
        }
        else if (!string.IsNullOrWhiteSpace(Region))
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(Region);
        }
    }
}

public sealed class OutboxOptions
{
    /// <summary>Run the background publisher in this process.</summary>
    public bool Enabled { get; set; } = true;

    public int PollIntervalSeconds { get; set; } = 5;

    public int BatchSize { get; set; } = 50;

    /// <summary>After this many failed attempts a message is left for an operator (see <c>last_error</c>).</summary>
    public int MaxAttempts { get; set; } = 10;
}

public sealed class SnsOptions
{
    /// <summary>The policy events topic. Not set: events are only logged (local development without LocalStack, tests).</summary>
    public string? TopicArn { get; set; }
}

public sealed class SqsOptions
{
    /// <summary>This service's inbox queue (subscribed to the quotation and payment topics). Not set: no consumer runs.</summary>
    public string? QueueUrl { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>Messages per receive call (1..10).</summary>
    public int MaxMessages { get; set; } = 10;

    /// <summary>Long-poll wait (0..20 s).</summary>
    public int WaitTimeSeconds { get; set; } = 20;

    /// <summary>First retry delay of a failed message; doubled on each further receive, up to <see cref="MaxBackoffSeconds"/>.</summary>
    public int BaseBackoffSeconds { get; set; } = 5;

    public int MaxBackoffSeconds { get; set; } = 300;
}
