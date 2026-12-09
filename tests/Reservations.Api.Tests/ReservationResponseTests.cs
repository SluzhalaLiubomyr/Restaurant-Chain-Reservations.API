using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Reservations.Api.Tests;

/// <summary>
/// The reservation detail and list responses carry the customer's name, the table number and the order id,
/// so a client can show a reservation and know whether it has an order without extra calls.
/// </summary>
public sealed class ReservationResponseTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Day = "2026-06-10"; // the fake clock's day, so an order can be opened

    [Fact]
    public async Task Detail_has_customer_name_table_number_and_no_order_id_before_an_order_is_opened()
    {
        var client = Client();
        var booking = await BookAsync(client, customerName: "Olena Kovalenko", tableNumber: 12);

        var reservation = await GetJsonAsync(client, $"/reservations/{booking.ReservationId}");

        Assert.Equal(booking.ReservationId, reservation.GetProperty("id").GetInt32());
        Assert.Equal("Olena Kovalenko", reservation.GetProperty("customerName").GetString());
        Assert.Equal(12, reservation.GetProperty("tableNumber").GetInt32());
        Assert.Equal(booking.TableId, reservation.GetProperty("tableId").GetInt32());
        Assert.Equal(JsonValueKind.Null, reservation.GetProperty("orderId").ValueKind);
    }

    [Fact]
    public async Task Detail_has_the_order_id_once_an_order_is_opened()
    {
        var client = Client();
        var booking = await BookAsync(client);
        await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");
        var orderId = await OpenOrderAsync(client, booking);

        var reservation = await GetJsonAsync(client, $"/reservations/{booking.ReservationId}");

        Assert.Equal(orderId, reservation.GetProperty("orderId").GetInt32());
    }

    [Fact]
    public async Task Create_and_status_change_responses_have_the_new_fields()
    {
        var client = Client();
        var booking = await BookAsync(client, customerName: "Taras Melnyk", tableNumber: 3);

        Assert.Equal("Taras Melnyk", booking.Created.GetProperty("customerName").GetString());
        Assert.Equal(3, booking.Created.GetProperty("tableNumber").GetInt32());
        Assert.Equal(JsonValueKind.Null, booking.Created.GetProperty("orderId").ValueKind);

        var confirmed = await PostAsync(client, $"/reservations/{booking.ReservationId}/confirm");

        Assert.Equal("Confirmed", confirmed.GetProperty("status").GetString());
        Assert.Equal("Taras Melnyk", confirmed.GetProperty("customerName").GetString());
        Assert.Equal(3, confirmed.GetProperty("tableNumber").GetInt32());
        Assert.Equal(JsonValueKind.Null, confirmed.GetProperty("orderId").ValueKind);
    }

    [Fact]
    public async Task List_items_have_the_order_id_only_for_reservations_with_an_order()
    {
        var client = Client();
        var restaurantId = await CreateRestaurantAsync(client);
        var withOrder = await BookAsync(client, restaurantId, tableNumber: 1, hour: 18);
        var withoutOrder = await BookAsync(client, restaurantId, tableNumber: 2, hour: 19);
        await PostAsync(client, $"/reservations/{withOrder.ReservationId}/confirm");
        var orderId = await OpenOrderAsync(client, withOrder);

        var page = await GetJsonAsync(client, $"/reservations?restaurantId={restaurantId}&date={Day}");

        var items = page.GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("id").GetInt32(), i => i.GetProperty("orderId"));
        Assert.Equal(2, items.Count);
        Assert.Equal(orderId, items[withOrder.ReservationId].GetInt32());
        Assert.Equal(JsonValueKind.Null, items[withoutOrder.ReservationId].ValueKind);
    }

    [Fact]
    public async Task Unknown_reservation_is_still_404()
    {
        var client = Client();

        var response = await client.GetAsync("/reservations/999999", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private HttpClient Client()
    {
        Assert.SkipWhen(api.SkipReason is not null, api.SkipReason ?? "");
        return api.CreateClient();
    }

    private sealed record Booking(int ReservationId, int RestaurantId, int TableId, JsonElement Created);

    private static async Task<Booking> BookAsync(
        HttpClient client, int? restaurantId = null, string customerName = "Iryna Shevchenko",
        int tableNumber = 5, int hour = 19)
    {
        var restaurant = restaurantId ?? await CreateRestaurantAsync(client);
        var table = await PostAsync(client, $"/restaurants/{restaurant}/tables", new { number = tableNumber, seats = 4 });
        var customer = await PostAsync(client, "/customers", new { name = customerName, phone = UniquePhone() });
        var created = await PostAsync(client, "/reservations", new
        {
            customerId = customer.GetProperty("id").GetInt32(),
            tableId = table.GetProperty("id").GetInt32(),
            startsAt = $"{Day}T{hour:00}:00:00",
            durationMinutes = 90,
            guestCount = 2,
        });
        return new Booking(created.GetProperty("id").GetInt32(), restaurant, table.GetProperty("id").GetInt32(), created);
    }

    private static async Task<int> CreateRestaurantAsync(HttpClient client)
    {
        var restaurant = await PostAsync(client, "/restaurants", new
        {
            name = $"Test {Guid.NewGuid():N}"[..20],
            address = "Khreshchatyk 1",
            openTime = "10:00",
            closeTime = "23:00",
        });
        return restaurant.GetProperty("id").GetInt32();
    }

    private static async Task<int> OpenOrderAsync(HttpClient client, Booking booking)
    {
        var waiter = await PostAsync(client, "/employees",
            new { name = "Andrii Bondar", restaurantId = booking.RestaurantId, position = "Waiter" });
        var order = await PostAsync(client, $"/reservations/{booking.ReservationId}/order",
            new { waiterId = waiter.GetProperty("id").GetInt32() });
        return order.GetProperty("id").GetInt32();
    }

    private static string UniquePhone() => "+38050" + Random.Shared.Next(1_000_000, 9_999_999);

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
