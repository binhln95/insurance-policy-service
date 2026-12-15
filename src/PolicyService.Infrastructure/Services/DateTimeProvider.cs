using PolicyService.Application.Common.Interfaces;

namespace PolicyService.Infrastructure.Services;

internal sealed class DateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
