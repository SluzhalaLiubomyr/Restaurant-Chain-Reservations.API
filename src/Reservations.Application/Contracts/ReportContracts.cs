using System.ComponentModel.DataAnnotations;

namespace Reservations.Application.Contracts;

/// <summary>A restaurant and an inclusive range of days (Europe/Kyiv local time).</summary>
public sealed class ReportPeriodQuery : IValidatableObject
{
    /// <summary>The restaurant.</summary>
    [Required, Range(1, int.MaxValue)]
    public int? RestaurantId { get; init; }

    /// <summary>First day of the period, e.g. <c>2026-11-01</c>.</summary>
    [Required]
    public DateOnly? From { get; init; }

    /// <summary>Last day of the period, inclusive, e.g. <c>2026-11-30</c>.</summary>
    [Required]
    public DateOnly? To { get; init; }

    /// <summary>Start of the first day.</summary>
    public DateTime FromStart() => From!.Value.ToDateTime(TimeOnly.MinValue);

    /// <summary>Start of the day after the last day: the exclusive upper bound.</summary>
    public DateTime ToExclusive() => To!.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From is { } from && To is { } to)
        {
            if (from > to)
                yield return new ValidationResult("'from' must not be after 'to'.", [nameof(From), nameof(To)]);
            if (to == DateOnly.MaxValue)
                yield return new ValidationResult("'to' is out of range.", [nameof(To)]);
        }
    }
}

/// <summary>A restaurant and a calendar month.</summary>
public sealed class ReportMonthQuery
{
    /// <summary>The restaurant.</summary>
    [Required, Range(1, int.MaxValue)]
    public int? RestaurantId { get; init; }

    /// <summary>Year, 2000–9998.</summary>
    [Required, Range(2000, 9998)]
    public int? Year { get; init; }

    /// <summary>Month, 1–12.</summary>
    [Required, Range(1, 12)]
    public int? Month { get; init; }

    /// <summary>Start of the month's first day.</summary>
    public DateTime MonthStart() => new(Year!.Value, Month!.Value, 1);

    /// <summary>Start of the next month: the exclusive upper bound.</summary>
    public DateTime MonthEnd() => MonthStart().AddMonths(1);
}

/// <summary>A restaurant's revenue for a period.</summary>
/// <param name="RestaurantId">The restaurant.</param>
/// <param name="From">First day of the period.</param>
/// <param name="To">Last day of the period, inclusive.</param>
/// <param name="OrderCount">Closed orders in the period.</param>
/// <param name="Revenue">Sum of their totals after discount, UAH.</param>
public sealed record RevenueReport(int RestaurantId, DateOnly From, DateOnly To, int OrderCount, decimal Revenue);

/// <summary>Average check of one waiter for a period.</summary>
/// <param name="WaiterId">The waiter's employee id.</param>
/// <param name="WaiterName">The waiter's name.</param>
/// <param name="OrderCount">Closed orders the waiter served in the period.</param>
/// <param name="AverageCheck">Average order total after discount, UAH, rounded to kopecks.</param>
public sealed record WaiterAverageCheck(int WaiterId, string WaiterName, int OrderCount, decimal AverageCheck);

/// <summary>A dish in the top-dishes report.</summary>
/// <param name="MenuItemId">The menu item.</param>
/// <param name="Name">The dish's name.</param>
/// <param name="Quantity">Total quantity sold in the month.</param>
public sealed record TopDish(int MenuItemId, string Name, int Quantity);
