using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Common;

/// <summary>Argument checks shared by the entities. Every failure is a <see cref="BusinessRuleException"/>.</summary>
internal static class Guard
{
    /// <summary>Requires non-blank text of at most <paramref name="maxLength"/> characters and returns it trimmed.</summary>
    public static string Text(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new BusinessRuleException($"{field} is required.");

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new BusinessRuleException($"{field} must be at most {maxLength} characters.");

        return trimmed;
    }

    /// <summary>Requires <paramref name="value"/> to be within [<paramref name="min"/>, <paramref name="max"/>].</summary>
    public static int InRange(int value, string field, int min, int max)
    {
        if (value < min || value > max)
            throw new BusinessRuleException($"{field} must be between {min} and {max}.");
        return value;
    }

    /// <summary>Requires a positive id of a referenced entity.</summary>
    public static int Id(int value, string field)
    {
        if (value <= 0)
            throw new BusinessRuleException($"{field} must be a positive id.");
        return value;
    }
}
