namespace PolicyService.Application.Common.Interfaces;

/// <summary>
/// Today's date in the business time zone (Policy:BusinessTimeZone). Policy dates are calendar dates in that zone: a
/// policy is in force from the start of its effective date to the end of its expiration date.
/// </summary>
public interface IBusinessCalendar
{
    DateOnly Today { get; }
}
