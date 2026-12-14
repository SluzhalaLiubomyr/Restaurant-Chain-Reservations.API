using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reservations.Domain.Entities;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Tests;

/// <summary>
/// Reservations use optimistic concurrency on <c>xmin</c>. Two requests can't be interleaved reliably over HTTP,
/// so each test plays the slower request with its own <see cref="AppDbContext"/>: it reads the reservation, a real
/// request changes it in between, and then the stale save must fail instead of overwriting that change.
/// </summary>
public sealed class ReservationConcurrencyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Day = "2026-06-10"; // the fake clock's day, so an order can be opened

    [Fact]
    public async Task A_cancel_that_read_the_reservation_before_an_order_was_opened_fails()
    {
        var client = Client();
        var booking = await BookAsync(client);
        await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");

        // The cancel request has loaded the reservation and found no order...
        using var scope = api.Services.CreateScope();
        var stale = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reservation = await stale.Reservations.FirstAsync(r => r.Id == booking.ReservationId, Ct);

        // ...then an order is opened...
        await OpenOrderAsync(client, booking);

        // ...so its save must not cancel a reservation that now has an order.
        reservation.Cancel(api.Clock);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync(Ct));
        Assert.Equal("Confirmed", await StatusAsync(client, booking.ReservationId));
    }

    [Fact]
    public async Task Opening_an_order_for_a_reservation_cancelled_meanwhile_fails()
    {
        var client = Client();
        var booking = await BookAsync(client);
        await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");
        var waiterId = await CreateWaiterAsync(client, booking.RestaurantId);

        // The open-order request has loaded the Confirmed reservation and built the order, as
        // OrdersController.Create does...
        using var scope = api.Services.CreateScope();
        var stale = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reservation = await stale.Reservations.FirstAsync(r => r.Id == booking.ReservationId, Ct);
        var restaurant = await stale.Restaurants.AsNoTracking().FirstAsync(r => r.Id == reservation.RestaurantId, Ct);
        var waiter = await stale.Employees.AsNoTracking().FirstAsync(e => e.Id == waiterId, Ct);
        var order = Order.Create(reservation, restaurant, waiter, completedVisits: 0, api.Clock);

        // ...then the reservation is cancelled...
        await PostAsync(client, $"/reservations/{booking.ReservationId}/cancel");

        // ...so saving the order must fail: Order.Create marked the reservation as having an order, so its row is
        // updated in the same save and the stale xmin is caught.
        stale.Orders.Add(order);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync(Ct));

        Assert.Equal("Cancelled", await StatusAsync(client, booking.ReservationId));
        var lookup = await client.GetAsync($"/reservations/{booking.ReservationId}/order", Ct);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, lookup.StatusCode);
    }

    [Fact]
    public async Task A_confirm_that_read_the_reservation_before_it_was_cancelled_fails()
    {
        var client = Client();
        var booking = await BookAsync(client);

        using var scope = api.Services.CreateScope();
        var stale = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reservation = await stale.Reservations.FirstAsync(r => r.Id == booking.ReservationId, Ct);

        await PostAsync(client, $"/reservations/{booking.ReservationId}/cancel");

        // Without the token this was last-write-wins and would turn the cancelled reservation back to Confirmed.
        reservation.Confirm(api.Clock);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync(Ct));
        Assert.Equal("Cancelled", await StatusAsync(client, booking.ReservationId));
    }

    [Fact]
    public async Task Opening_an_order_still_succeeds_without_a_concurrent_change()
    {
        var client = Client();
        var booking = await BookAsync(client);
        await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");

        var order = await OpenOrderAsync(client, booking);

        Assert.Equal("Open", order.GetProperty("status").GetString());
        Assert.Equal("Confirmed", await StatusAsync(client, booking.ReservationId));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Client()
    {
        Assert.SkipWhen(api.SkipReason is not null, api.SkipReason ?? "");
        return api.CreateClient();
    }

    private sealed record Booking(int ReservationId, int RestaurantId);

    private static async Task<Booking> BookAsync(HttpClient client)
    {
        var restaurant = await PostAsync(client, "/restaurants", new
        {
            name = $"Test {Guid.NewGuid():N}"[..20],
            address = "Khreshchatyk 1",
            openTime = "10:00",
            closeTime = "23:00",
        });
        var restaurantId = restaurant.GetProperty("id").GetInt32();
        var table = await PostAsync(client, $"/restaurants/{restaurantId}/tables", new { number = 1, seats = 4 });
        var customer = await PostAsync(client, "/customers",
            new { name = "Iryna Shevchenko", phone = "+38050" + Random.Shared.Next(1_000_000, 9_999_999) });
        var created = await PostAsync(client, "/reservations", new
        {
            customerId = customer.GetProperty("id").GetInt32(),
            tableId = table.GetProperty("id").GetInt32(),
            startsAt = $"{Day}T19:00:00",
            durationMinutes = 90,
            guestCount = 2,
        });
        return new Booking(created.GetProperty("id").GetInt32(), restaurantId);
    }

    private static async Task<int> CreateWaiterAsync(HttpClient client, int restaurantId)
    {
        var waiter = await PostAsync(client, "/employees",
            new { name = "Andrii Bondar", restaurantId, position = "Waiter" });
        return waiter.GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> OpenOrderAsync(HttpClient client, Booking booking) =>
        await PostAsync(client, $"/reservations/{booking.ReservationId}/order",
            new { waiterId = await CreateWaiterAsync(client, booking.RestaurantId) });

    private static async Task<string?> StatusAsync(HttpClient client, int reservationId)
    {
        var response = await client.GetAsync($"/reservations/{reservationId}", Ct);
        var reservation = await ReadSuccessAsync(response);
        return reservation.GetProperty("status").GetString();
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string url, object? body = null)
    {
        var response = await client.PostAsJsonAsync(url, body ?? new { }, Ct);
        return await ReadSuccessAsync(response);
    }

    private static async Task<JsonElement> ReadSuccessAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
