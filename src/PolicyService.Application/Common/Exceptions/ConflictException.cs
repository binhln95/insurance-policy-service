namespace PolicyService.Application.Common.Exceptions;

/// <summary>The request conflicts with existing data, e.g. a quote number already used.</summary>
public sealed class ConflictException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    /// <summary>Stable, machine-readable reason, e.g. <c>policy.already_issued</c>.</summary>
    public string Code { get; } = code;
}
