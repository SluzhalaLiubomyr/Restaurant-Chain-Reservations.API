using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Reservations.Api.Tests;

/// <summary>
/// <c>GET /orders</c> lists orders page by page with the customer's name, the table number, the waiter's name and
/// the totals, filtered by restaurant, waiter, day of the visit and status.
/// </summary>
public sealed class OrderListTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Day = "2026-06-10"; // the fake clock's day, so an order can be opened

    [Fact]
    public async Task Lists_an_order_with_names_and_totals()
    {
        var client = Client();
        var setup = await OpenOrderAsync(client, tableNumber: 7);
        var dish = await PostAsync(client, $"/restaurants/{setup.RestaurantId}/menu-items",
            new { name = "Varenyky", category = "Mains", price = 99.90m, isAvailable = true });
        await PostAsync(client, $"/orders/{setup.OrderId}/items",
            new { menuItemId = dish.GetProperty("id").GetInt32(), quantity = 3 });

        var page = await GetJsonAsync(client, $"/orders?restaurantId={setup.RestaurantId}");

        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(setup.OrderId, row.GetProperty("id").GetInt32());
        Assert.Equal(setup.ReservationId, row.GetProperty("reservationId").GetInt32());
        Assert.Equal("Iryna Shevchenko", row.GetProperty("customerName").GetString());
        Assert.Equal(7, row.GetProperty("tableNumber").GetInt32());
        Assert.Equal("Andrii Bondar", row.GetProperty("waiterName").GetString());
        Assert.Equal("Open", row.GetProperty("status").GetString());
        Assert.Equal(1, row.GetProperty("itemCount").GetInt32());
        Assert.Equal(299.70m, row.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Filters_combine_and_pages_split_the_rows()
    {
        var client = Client();
        var first = await OpenOrderAsync(client, tableNumber: 1);
        var second = await OpenOrderAsync(client, tableNumber: 2, restaurantId: first.RestaurantId);

        var byWaiter = await GetJsonAsync(client, $"/orders?restaurantId={first.RestaurantId}&waiterId={second.WaiterId}");
        Assert.Equal(second.OrderId, Assert.Single(byWaiter.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());

        var closed = await GetJsonAsync(client, $"/orders?restaurantId={first.RestaurantId}&status=Closed");
        Assert.Equal(0, closed.GetProperty("totalCount").GetInt32());

        var otherDay = await GetJsonAsync(client, $"/orders?restaurantId={first.RestaurantId}&date=2026-06-11");
        Assert.Equal(0, otherDay.GetProperty("totalCount").GetInt32());

        var page2 = await GetJsonAsync(client, $"/orders?restaurantId={first.RestaurantId}&date={Day}&pageSize=1&page=2");
        Assert.Equal(2, page2.GetProperty("totalCount").GetInt32());
        // Newest first, so the second page holds the first order.
        Assert.Equal(first.OrderId, Assert.Single(page2.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task An_unknown_waiter_is_404()
    {
        var response = await Client().GetAsync("/orders?waiterId=999999", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_invalid_status_is_400()
    {
        var response = await Client().GetAsync("/orders?status=Paid", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private HttpClient Client()
    {
        Assert.SkipWhen(api.SkipReason is not null, api.SkipReason ?? "");
        return api.CreateClient();
    }

    private sealed record OpenedOrder(int OrderId, int ReservationId, int RestaurantId, int WaiterId);

    /// <summary>Books a table for today, confirms the booking and opens an order with a new waiter. Creates a
    /// restaurant unless one is given.</summary>
    private async Task<OpenedOrder> OpenOrderAsync(HttpClient client, int tableNumber, int? restaurantId = null)
    {
        if (restaurantId is null)
        {
            var restaurant = await PostAsync(client, "/restaurants", new
            {
                name = $"Test {Guid.NewGuid():N}"[..20],
                address = "Khreshchatyk 1",
                openTime = "10:00",
                closeTime = "23:00",
            });
            restaurantId = restaurant.GetProperty("id").GetInt32();
        }

        var table = await PostAsync(client, $"/restaurants/{restaurantId}/tables", new { number = tableNumber, seats = 4 });
        var customer = await PostAsync(client, "/customers",
            new { name = "Iryna Shevchenko", phone = "+38050" + Random.Shared.Next(1_000_000, 9_999_999) });
        var reservation = await PostAsync(client, "/reservations", new
        {
            customerId = customer.GetProperty("id").GetInt32(),
            tableId = table.GetProperty("id").GetInt32(),
            startsAt = $"{Day}T19:00:00",
            durationMinutes = 90,
            guestCount = 2,
        });
        var reservationId = reservation.GetProperty("id").GetInt32();
        await PostAsync(client, $"/reservations/{reservationId}/confirm");

        var waiter = await PostAsync(client, "/employees",
            new { name = "Andrii Bondar", restaurantId, position = "Waiter" });
        var waiterId = waiter.GetProperty("id").GetInt32();
        // Orders are listed newest first by opening time, so each one is opened a moment after the last.
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var order = await PostAsync(client, $"/reservations/{reservationId}/order", new { waiterId });

        return new OpenedOrder(order.GetProperty("id").GetInt32(), reservationId, restaurantId.Value, waiterId);
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string url, object? body = null)
    {
        var response = await client.PostAsJsonAsync(url, body ?? new { }, TestContext.Current.CancellationToken);
        return await ReadSuccessAsync(response);
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url) =>
        await ReadSuccessAsync(await client.GetAsync(url, TestContext.Current.CancellationToken));

    private static async Task<JsonElement> ReadSuccessAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
