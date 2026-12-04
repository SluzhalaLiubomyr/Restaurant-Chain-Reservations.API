using Microsoft.Extensions.Time.Testing;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Rule 5: Created → Confirmed (before the start); Created | Confirmed → Cancelled (before the start);
/// Created | Confirmed → NoShow (at or after the start); Confirmed → Completed. Everything else is refused.
/// </summary>
public class ReservationLifecycleTests
{
    public enum Action { Confirm, Cancel, NoShow, Complete }

    /// <summary>Every (action, from-status) pair and whether the transition is allowed.</summary>
    public static TheoryData<Action, ReservationStatus, bool> Transitions()
    {
        var allowed = new Dictionary<Action, ReservationStatus[]>
        {
            [Action.Confirm] = [ReservationStatus.Created],
            [Action.Cancel] = [ReservationStatus.Created, ReservationStatus.Confirmed],
            [Action.NoShow] = [ReservationStatus.Created, ReservationStatus.Confirmed],
            [Action.Complete] = [ReservationStatus.Confirmed],
        };
        var data = new TheoryData<Action, ReservationStatus, bool>();
        foreach (var action in Enum.GetValues<Action>())
        foreach (var status in Enum.GetValues<ReservationStatus>())
            data.Add(action, status, allowed[action].Contains(status));
        return data;
    }

    [Theory]
    [MemberData(nameof(Transitions))]
    public void Transition_IsAllowedOnlyFromItsSourceStatuses(Action action, ReservationStatus from, bool allowed)
    {
        var clock = Clock();
        var reservation = Book(Tomorrow(19), clock: clock).WithStatus(from);
        if (action == Action.NoShow)
            clock.SetUtcNow(clock.GetUtcNow().AddDays(2)); // well after the start; timing is not under test

        void Act() => Apply(action, reservation, clock);

        if (allowed)
        {
            Act();
            Assert.Equal(Expected(action), reservation.Status);
        }
        else
        {
            var ex = Assert.Throws<BusinessRuleException>(Act);
            Assert.Contains(from.ToString(), ex.Message);
            Assert.Equal(from, reservation.Status);
        }
    }

    [Fact]
    public void Cancel_OneMinuteBeforeStart_IsAllowed()
    {
        var (reservation, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));

        reservation.Cancel(clock);

        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Cancel_AtOrAfterStart_IsRefused(int minutesAfterStart)
    {
        var (reservation, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(minutesAfterStart));

        var ex = Assert.Throws<BusinessRuleException>(() => reservation.Cancel(clock));

        Assert.Contains("already started", ex.Message);
        Assert.Equal(ReservationStatus.Created, reservation.Status);
    }

    [Fact]
    public void NoShow_OneMinuteBeforeStart_IsRefused()
    {
        var (reservation, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));

        Assert.Throws<BusinessRuleException>(() => reservation.MarkNoShow(clock));
        Assert.Equal(ReservationStatus.Created, reservation.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void NoShow_AtOrAfterStart_IsAllowed(int minutesAfterStart)
    {
        var (reservation, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(minutesAfterStart));

        reservation.MarkNoShow(clock);

        Assert.Equal(ReservationStatus.NoShow, reservation.Status);
    }

    [Fact]
    public void NoShow_FromCreated_IsAllowed()
    {
        var (reservation, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromDays(1));

        reservation.MarkNoShow(clock);

        Assert.Equal(ReservationStatus.NoShow, reservation.Status);
    }

    [Fact]
    public void Confirm_AfterStart_IsRefused()
    {
        var (reservation, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromDays(1));

        Assert.Throws<BusinessRuleException>(() => reservation.Confirm(clock));
    }

    [Fact]
    public void Complete_AfterConfirm_IsAllowed()
    {
        var (reservation, clock) = BookedTomorrowNoon();
        reservation.Confirm(clock);

        reservation.Complete();

        Assert.Equal(ReservationStatus.Completed, reservation.Status);
    }

    [Fact]
    public void CancelledSlot_CanBeBookedAgain()
    {
        var (cancelled, clock) = BookedTomorrowNoon();
        cancelled.Cancel(clock);

        var again = Book(Tomorrow(12), clock: clock, existing: [cancelled]);

        Assert.Equal(ReservationStatus.Created, again.Status);
    }

    [Fact]
    public void NoShowSlot_CanBeBookedAgain()
    {
        var (missed, clock) = BookedTomorrowNoon();
        clock.Advance(TimeSpan.FromDays(1)); // 12:00 tomorrow: the guest didn't come
        missed.MarkNoShow(clock);

        // A walk-in later in the same (now freed) slot.
        var walkIn = Book(Tomorrow(12, 30), duration: TimeSpan.FromHours(1), clock: clock, existing: [missed]);

        Assert.Equal(ReservationStatus.Created, walkIn.Status);
    }

    /// <summary>A Created reservation tomorrow 12:00–14:00 and its clock (today 12:00).</summary>
    private static (Reservation, FakeTimeProvider) BookedTomorrowNoon()
    {
        var clock = Clock();
        return (Book(Tomorrow(12), clock: clock), clock);
    }

    private static void Apply(Action action, Reservation reservation, TimeProvider clock)
    {
        switch (action)
        {
            case Action.Confirm: reservation.Confirm(clock); break;
            case Action.Cancel: reservation.Cancel(clock); break;
            case Action.NoShow: reservation.MarkNoShow(clock); break;
            case Action.Complete: reservation.Complete(); break;
        }
    }

    private static ReservationStatus Expected(Action action) => action switch
    {
        Action.Confirm => ReservationStatus.Confirmed,
        Action.Cancel => ReservationStatus.Cancelled,
        Action.NoShow => ReservationStatus.NoShow,
        _ => ReservationStatus.Completed,
    };
}
