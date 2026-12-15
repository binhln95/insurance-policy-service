namespace PolicyService.Application.Common.Exceptions;

/// <summary>A service this one depends on did not answer usably. The request can be retried.</summary>
public sealed class IntegrationException(string service, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Service { get; } = service;
}
