using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Rule 3: an active (Created / Confirmed) booking blocks its table from its start until
/// 15 minutes after its end, and a new booking also needs 15 minutes before the next one.
/// </summary>
public class NoOverlapRuleTests
{
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    /// <summary>An existing booking tomorrow 12:00–14:00 on the default table.</summary>
    private static Reservation Existing() => Book(Tomorrow(12));

    [Fact]
    public void StartingFourteenMinutesAfterEnd_Conflicts()
    {
        var ex = Assert.Throws<BusinessRuleException>(() => Book(Tomorrow(14, 14), existing: [Existing()]));

        Assert.Contains("15 minutes", ex.Message);
    }

    [Fact]
    public void StartingFifteenMinutesAfterEnd_IsAccepted()
    {
        var reservation = Book(Tomorrow(14, 15), existing: [Existing()]);

        Assert.Equal(Tomorrow(14, 15), reservation.StartsAt);
    }

    [Fact]
    public void EndingFourteenMinutesBeforeStart_Conflicts()
    {
        // 09:46–11:46, then the existing booking starts at 12:00.
        Assert.Throws<BusinessRuleException>(() => Book(Tomorrow(9, 46), existing: [Existing()]));
    }

    [Fact]
    public void EndingFifteenMinutesBeforeStart_IsAccepted()
    {
        // 09:45–11:45, then the existing booking starts at 12:00.
        var reservation = Book(Tomorrow(9, 45), existing: [Existing()]);

        Assert.Equal(Tomorrow(11, 45), reservation.EndsAt);
    }

    [Theory]
    [InlineData(12, 0, 120)]  // identical slot
    [InlineData(11, 0, 240)]  // surrounds the existing booking
    [InlineData(12, 30, 60)]  // inside the existing booking
    [InlineData(13, 0, 120)]  // partial overlap at the end
    [InlineData(11, 0, 90)]   // partial overlap at the start
    public void Overlap_Conflicts(int hour, int minute, int minutes)
    {
        Assert.Throws<BusinessRuleException>(() =>
            Book(Tomorrow(hour, minute), duration: TimeSpan.FromMinutes(minutes), existing: [Existing()]));
    }

    [Theory]
    [InlineData(ReservationStatus.Created)]
    [InlineData(ReservationStatus.Confirmed)]
    public void ActiveStatuses_Block(ReservationStatus status)
    {
        Assert.Throws<BusinessRuleException>(() =>
            Book(Tomorrow(12), existing: [Existing().WithStatus(status)]));
    }

    [Theory]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.NoShow)]
    [InlineData(ReservationStatus.Completed)]
    public void InactiveStatuses_DoNotBlock(ReservationStatus status)
    {
        var reservation = Book(Tomorrow(12), existing: [Existing().WithStatus(status)]);

        Assert.Equal(ReservationStatus.Created, reservation.Status);
    }

    [Fact]
    public void DifferentTable_NeverConflicts()
    {
        var existing = Existing();

        Assert.False(ReservationRules.Conflicts(existing, existing.TableId + 1, existing.StartsAt, TwoHours));
        Assert.True(ReservationRules.Conflicts(existing, existing.TableId, existing.StartsAt, TwoHours));
    }

    [Fact]
    public void OnlyTheConflictingBookingIsReported()
    {
        var morning = Book(Tomorrow(9));    // 09:00–11:00
        var evening = Book(Tomorrow(18));   // 18:00–20:00

        var ex = Assert.Throws<BusinessRuleException>(() =>
            Book(Tomorrow(20, 10), existing: [morning, evening]));

        Assert.Contains("18:00", ex.Message);
        Assert.Equal(Tomorrow(11, 15), Book(Tomorrow(11, 15), existing: [morning, evening]).StartsAt);
    }
}
