using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Reservations.Api.Tests;

/// <summary>
/// Runs the real API in memory against a throwaway PostgreSQL database, created and migrated on start and
/// dropped at the end. The server comes from <c>RESERVATIONS_TEST_DB</c> (an Npgsql connection string without
/// a database), by default the docker-compose <c>db</c> service on localhost:5432. When no server answers,
/// the tests are skipped rather than failed.
/// The clock is fixed at <see cref="Now"/>, so bookings and orders can be made on a known day.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>2026-06-10 12:00 in Kyiv (UTC+3 in summer).</summary>
    public static readonly DateTimeOffset Now = new(2026, 6, 10, 9, 0, 0, TimeSpan.Zero);

    private const string DefaultServer = "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    private readonly string _serverConnectionString =
        Environment.GetEnvironmentVariable("RESERVATIONS_TEST_DB") is { Length: > 0 } server ? server : DefaultServer;

    private readonly string _databaseName = $"reservations_test_{Guid.NewGuid():N}";

    /// <summary>Why the database is unavailable, or null when the tests can run.</summary>
    public string? SkipReason { get; private set; }

    public FakeTimeProvider Clock { get; } = new(Now);

    private string DatabaseConnectionString =>
        new NpgsqlConnectionStringBuilder(_serverConnectionString) { Database = _databaseName }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        try
        {
            await using var connection = new NpgsqlConnection(
                new NpgsqlConnectionStringBuilder(_serverConnectionString) { Timeout = 3 }.ConnectionString);
            await connection.OpenAsync();
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or System.Net.Sockets.SocketException)
        {
            SkipReason = $"PostgreSQL is not reachable ({ex.Message}). Start it with `docker compose up -d db` " +
                         "or set RESERVATIONS_TEST_DB.";
            return;
        }

        // Starting the host applies the migrations (Database:MigrateOnStartup), which creates the database.
        _ = Server;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", DatabaseConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (SkipReason is not null)
            return;

        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_serverConnectionString);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
    }
}
