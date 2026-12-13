using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Reservations.Api.Tests;

/// <summary>
/// <c>GET /reservations/{id}/order</c> finds a reservation's order. It answers 404 both for an unknown reservation
/// and for a reservation without an order, and the problem detail tells the two apart.
/// </summary>
public sealed class ReservationOrderTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Day = "2026-06-10"; // the fake clock's day, so an order can be opened

    [Fact]
    public async Task Returns_the_reservations_order_in_the_order_shape()
    {
        var client = Client();
        var booking = await BookAsync(client);
        await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");
        var opened = await OpenOrderAsync(client, booking);

        var order = await GetJsonAsync(client, $"/reservations/{booking.ReservationId}/order");

        Assert.Equal(opened.GetProperty("id").GetInt32(), order.GetProperty("id").GetInt32());
        Assert.Equal(booking.ReservationId, order.GetProperty("reservationId").GetInt32());
        Assert.Equal(booking.RestaurantId, order.GetProperty("restaurantId").GetInt32());
        Assert.Equal(opened.GetProperty("waiterId").GetInt32(), order.GetProperty("waiterId").GetInt32());
        Assert.Equal("Open", order.GetProperty("status").GetString());
        Assert.Equal(0, order.GetProperty("items").GetArrayLength());
        Assert.Equal(0m, order.GetProperty("total").GetDecimal());
        // The same body as GET /orders/{id}.
        var byId = await GetJsonAsync(client, $"/orders/{opened.GetProperty("id").GetInt32()}");
        Assert.Equal(byId.GetRawText(), order.GetRawText());
    }

    [Fact]
    public async Task Includes_the_order_lines()
    {
        var client = Client();
        var booking = await BookAsync(client);
        await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");
        var opened = await OpenOrderAsync(client, booking);
        var dish = await PostAsync(client, $"/restaurants/{booking.RestaurantId}/menu-items",
            new { name = "Borshch", category = "Soups", price = 120.50m, isAvailable = true });
        await PostAsync(client, $"/orders/{opened.GetProperty("id").GetInt32()}/items",
            new { menuItemId = dish.GetProperty("id").GetInt32(), quantity = 2 });

        var order = await GetJsonAsync(client, $"/reservations/{booking.ReservationId}/order");

        var line = Assert.Single(order.GetProperty("items").EnumerateArray());
        Assert.Equal("Borshch", line.GetProperty("menuItemName").GetString());
        Assert.Equal(2, line.GetProperty("quantity").GetInt32());
        Assert.Equal(241.00m, order.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task A_reservation_without_an_order_is_404_saying_it_has_no_order_yet()
    {
        var client = Client();
        var booking = await BookAsync(client);

        var problem = await GetProblemAsync(client, $"/reservations/{booking.ReservationId}/order");

        Assert.Equal($"Reservation {booking.ReservationId} has no order yet.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task An_unknown_reservation_is_404_saying_the_reservation_was_not_found()
    {
        var client = Client();

        var problem = await GetProblemAsync(client, "/reservations/999999/order");

        Assert.Equal("Reservation with id '999999' was not found.", problem.GetProperty("detail").GetString());
    }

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

    private static async Task<JsonElement> OpenOrderAsync(HttpClient client, Booking booking)
    {
        var waiter = await PostAsync(client, "/employees",
            new { name = "Andrii Bondar", restaurantId = booking.RestaurantId, position = "Waiter" });
        return await PostAsync(client, $"/reservations/{booking.ReservationId}/order",
            new { waiterId = waiter.GetProperty("id").GetInt32() });
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string url, object? body = null)
    {
        var response = await client.PostAsJsonAsync(url, body ?? new { }, TestContext.Current.CancellationToken);
        return await ReadSuccessAsync(response);
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url) =>
        await ReadSuccessAsync(await client.GetAsync(url, TestContext.Current.CancellationToken));

    private static async Task<JsonElement> GetProblemAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<JsonElement> ReadSuccessAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
