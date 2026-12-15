using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;

namespace PolicyService.Infrastructure.Persistence.Converters;

internal sealed class PolicyIdConverter() : ValueConverter<PolicyId, Guid>(id => id.Value, value => new PolicyId(value));

internal sealed class EndorsementIdConverter() : ValueConverter<EndorsementId, Guid>(id => id.Value, value => new EndorsementId(value));

internal sealed class RenewalIdConverter() : ValueConverter<RenewalId, Guid>(id => id.Value, value => new RenewalId(value));

/// <summary>
/// Stores enums as snake_case text (e.g. <c>PendingInformation</c> → <c>pending_information</c>) guarded by a CHECK
/// constraint, instead of Postgres ENUM types, so adding a member is a simple migration.
/// </summary>
internal sealed class SnakeCaseEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => EnumNaming.ToSnakeCase(value.ToString()),
    value => Enum.Parse<TEnum>(value.Replace("_", string.Empty), true))
    where TEnum : struct, Enum;

internal static class EnumNaming
{
    public static string ToSnakeCase(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}

internal static class EnumCheck
{
    /// <summary>SQL for <c>column IN ('a','b',...)</c> built from the enum's members.</summary>
    public static string In<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{EnumNaming.ToSnakeCase(n)}'"))})";
}

/// <summary>Immutable snapshots and small value collections stored as <c>jsonb</c>, only loaded with their aggregate.</summary>
internal static class JsonColumn
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
}

internal sealed class JsonValueConverter<T>() : ValueConverter<T, string>(
    value => JsonColumn.Serialize(value),
    json => JsonColumn.Deserialize<T>(json))
    where T : class;

/// <summary>Compares JSON-stored values by their serialized form, so EF Core detects replaced or changed values.</summary>
internal sealed class JsonValueComparer<T>() : ValueComparer<T>(
    (a, b) => JsonColumn.Serialize(a) == JsonColumn.Serialize(b),
    v => JsonColumn.Serialize(v).GetHashCode(),
    v => JsonColumn.Deserialize<T>(JsonColumn.Serialize(v)))
    where T : class;
