using System.Net.Http.Json;
using System.Text.Json;

namespace Reservations.Api.Tests;

/// <summary>
/// The availability search can leave one reservation out, so that editing a reservation can keep its table
/// (or shift slightly within its own slot) instead of being blocked by itself.
/// </summary>
public sealed class AvailabilityExcludeTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Day = "2026-06-11"; // the day after the fake clock's day

    [Fact]
    public async Task A_reservation_hides_its_own_table_unless_it_is_excluded()
    {
        var client = Client();
        var setup = await BookAsync(client);
        var search = $"/restaurants/{setup.RestaurantId}/available-tables?date={Day}&time=19:30&duration=120&guests=2";

        var without = await GetTableIdsAsync(client, search);
        var excluding = await GetTableIdsAsync(client, $"{search}&excludeReservationId={setup.ReservationId}");

        Assert.DoesNotContain(setup.TableId, without);
        Assert.Contains(setup.TableId, excluding);
    }

    [Fact]
    public async Task Excluding_one_reservation_still_respects_the_others()
    {
        var client = Client();
        var setup = await BookAsync(client);
        var other = await BookAsync(client, setup.RestaurantId, setup.TableId, hour: 21);
        var search = $"/restaurants/{setup.RestaurantId}/available-tables?date={Day}&time=20:00&duration=120&guests=2";

        var excluding = await GetTableIdsAsync(client, $"{search}&excludeReservationId={setup.ReservationId}");

        Assert.NotEqual(setup.ReservationId, other.ReservationId);
        Assert.DoesNotContain(setup.TableId, excluding); // 20:00–22:00 overlaps the 21:00 booking
    }

    [Fact]
    public async Task An_invalid_exclude_id_is_a_400()
    {
        var client = Client();
        var setup = await BookAsync(client);

        var response = await client.GetAsync(
            $"/restaurants/{setup.RestaurantId}/available-tables?date={Day}&time=19:00&guests=2&excludeReservationId=0",
            TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    private HttpClient Client()
    {
        Assert.SkipWhen(api.SkipReason is not null, api.SkipReason ?? "");
        return api.CreateClient();
    }

    private sealed record Booking(int ReservationId, int RestaurantId, int TableId);

    private static async Task<Booking> BookAsync(HttpClient client, int? restaurantId = null, int? tableId = null, int hour = 19)
    {
        var restaurant = restaurantId ?? (await PostAsync(client, "/restaurants", new
        {
            name = $"Test {Guid.NewGuid():N}"[..20],
            address = "Khreshchatyk 1",
            openTime = "10:00",
            closeTime = "23:00",
        })).GetProperty("id").GetInt32();
        var table = tableId ?? (await PostAsync(client, $"/restaurants/{restaurant}/tables", new { number = 1, seats = 4 }))
            .GetProperty("id").GetInt32();
        var customer = await PostAsync(client, "/customers",
            new { name = "Iryna Shevchenko", phone = "+38050" + Random.Shared.Next(1_000_000, 9_999_999) });
        var created = await PostAsync(client, "/reservations", new
        {
            customerId = customer.GetProperty("id").GetInt32(),
            tableId = table,
            startsAt = $"{Day}T{hour:00}:00:00",
            durationMinutes = 90,
            guestCount = 2,
        });
        return new Booking(created.GetProperty("id").GetInt32(), restaurant, table);
    }

    private static async Task<List<int>> GetTableIdsAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {url}: {text}");
        return JsonDocument.Parse(text).RootElement.EnumerateArray().Select(t => t.GetProperty("id").GetInt32()).ToList();
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {url}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
