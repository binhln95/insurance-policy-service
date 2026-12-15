namespace PolicyService.Domain.Common;

internal static class Guard
{
    public static string NotEmpty(string? value, string code, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException(code, $"{field} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException(code, $"{field} must be at most {maxLength} characters.");
        }

        return trimmed;
    }

    /// <summary>Trims an optional value; blank becomes <c>null</c>.</summary>
    public static string? Optional(string? value, string code, string field, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : NotEmpty(value, code, field, maxLength);

    /// <summary>A business code: trimmed and upper-cased, e.g. <c>asthma</c> → <c>ASTHMA</c>.</summary>
    public static string Code(string? value, string code, string field, int maxLength = 100) =>
        NotEmpty(value, code, field, maxLength).ToUpperInvariant();

    /// <summary>Distinct upper-cased codes, blanks dropped, original order kept.</summary>
    public static IReadOnlyList<string> Codes(IEnumerable<string>? values, string code, string field, int maxLength = 100) =>
        (values ?? [])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => Code(v, code, field, maxLength))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    public static void Utc(DateTime value, string field)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException($"{field} must be a UTC DateTime.", field);
        }
    }

    public static void NotEmpty(Guid value, string code, string field)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException(code, $"{field} is required.");
        }
    }
}
