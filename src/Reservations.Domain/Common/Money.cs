namespace Reservations.Domain.Common;

/// <summary>Money is UAH in <see cref="decimal"/>, rounded to whole kopecks with midpoint away from zero.</summary>
public static class Money
{
    /// <summary>
    /// Rounds an amount to kopecks (two decimals), midpoint away from zero. The result always has a scale
    /// of two, so 0 comes back as 0.00, just as it reads from a numeric(12,2) column.
    /// </summary>
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;
}
