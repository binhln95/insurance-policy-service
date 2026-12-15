using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PolicyService.Application;
using PolicyService.Application.Common.Interfaces;

namespace PolicyService.Infrastructure.Services;

/// <summary>Today in Policy:BusinessTimeZone (UTC if the zone is unknown on this host, with a warning).</summary>
internal sealed class BusinessCalendar : IBusinessCalendar
{
    private readonly IDateTimeProvider _clock;
    private readonly TimeZoneInfo _zone;

    public BusinessCalendar(IDateTimeProvider clock, IOptions<PolicyServiceOptions> options, ILogger<BusinessCalendar> logger)
    {
        _clock = clock;
        try
        {
            _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.BusinessTimeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            logger.LogWarning("Business time zone {Zone} not found; using UTC.", options.Value.BusinessTimeZone);
            _zone = TimeZoneInfo.Utc;
        }
    }

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _zone));
}
