using Reservations.Domain.Common;

namespace Reservations.Domain.Entities;

/// <summary>
/// A restaurant of the chain. It has one opening-hours pair that applies every day.
/// When <see cref="CloseTime"/> is at or before <see cref="OpenTime"/>, the restaurant
/// closes after midnight (e.g. 18:00–02:00). Equal times mean it is open around the clock.
/// </summary>
public class Restaurant
{
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 500;

    public int Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string Address { get; private set; } = null!;
    public TimeOnly OpenTime { get; private set; }
    public TimeOnly CloseTime { get; private set; }

    /// <summary>True when the daily window ends on the next calendar day.</summary>
    public bool ClosesAfterMidnight => CloseTime <= OpenTime;

    /// <summary>Length of the daily opening window.</summary>
    public TimeSpan OpeningDuration => ClosesAfterMidnight
        ? TimeSpan.FromDays(1) - (OpenTime - CloseTime)
        : CloseTime - OpenTime;

    /// <summary>
    /// True when the whole interval [<paramref name="start"/>, <paramref name="end"/>] lies inside one opening
    /// window. Starting exactly at opening and ending exactly at closing both count as inside. A window that
    /// closes after midnight belongs to the day it opened, so a 01:00 visit falls in the previous evening's window.
    /// </summary>
    public bool IsOpenDuring(DateTime start, DateTime end)
    {
        if (end < start)
            return false;
        if (OpeningDuration >= TimeSpan.FromDays(1))
            return true; // open around the clock

        // Only the window that opened on the start's day or on the day before can contain the start.
        for (var day = start.Date.AddDays(-1); day <= start.Date; day = day.AddDays(1))
        {
            var opensAt = day + OpenTime.ToTimeSpan();
            var closesAt = opensAt + OpeningDuration;
            if (start >= opensAt && end <= closesAt)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The opening day a moment belongs to. For a restaurant that closes after midnight (but not around the
    /// clock), the small hours before closing belong to the evening before: with 18:00–02:00, 01:00 on the 11th
    /// is the 10th's opening. Every other moment, closed hours included, belongs to its own calendar date.
    /// The web client's <c>openingDayOf</c> uses the same rule.
    /// </summary>
    public DateOnly OpeningDayOf(DateTime moment)
    {
        var date = DateOnly.FromDateTime(moment);
        var aroundTheClock = OpeningDuration >= TimeSpan.FromDays(1);
        return ClosesAfterMidnight && !aroundTheClock && TimeOnly.FromDateTime(moment) < CloseTime
            ? date.AddDays(-1)
            : date;
    }

    private Restaurant() { } // EF Core

    public static Restaurant Create(string name, string address, TimeOnly openTime, TimeOnly closeTime)
    {
        var restaurant = new Restaurant();
        restaurant.Update(name, address, openTime, closeTime);
        return restaurant;
    }

    public void Update(string name, string address, TimeOnly openTime, TimeOnly closeTime)
    {
        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        Address = Guard.Text(address, nameof(Address), AddressMaxLength);
        OpenTime = openTime;
        CloseTime = closeTime;
    }
}
