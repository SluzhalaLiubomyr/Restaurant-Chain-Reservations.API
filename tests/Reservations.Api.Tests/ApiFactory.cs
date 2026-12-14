using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Reservations.Api.Tests;

/// <summary>
/// Runs the real API in memory against a throwaway PostgreSQL database, created and migrated on start and
/// dropped at the end. <see cref="TestDatabaseServer"/> picks the server: <c>RESERVATIONS_TEST_DB</c>, the
/// docker-compose <c>db</c> service, or a Testcontainers container. With none, the tests are skipped locally
/// and fail in CI.
/// The clock is fixed at <see cref="Now"/>, so bookings and orders can be made on a known day.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>2026-06-10 12:00 in Kyiv (UTC+3 in summer).</summary>
    public static readonly DateTimeOffset Now = new(2026, 6, 10, 9, 0, 0, TimeSpan.Zero);

    private string _serverConnectionString = "";

    private readonly string _databaseName = $"reservations_test_{Guid.NewGuid():N}";

    /// <summary>Why the database is unavailable, or null when the tests can run.</summary>
    public string? SkipReason { get; private set; }

    public FakeTimeProvider Clock { get; } = new(Now);

    private string DatabaseConnectionString =>
        new NpgsqlConnectionStringBuilder(_serverConnectionString) { Database = _databaseName }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        var server = await TestDatabaseServer.GetAsync();
        if (server.ConnectionString is null)
        {
            if (TestDatabaseServer.IsRequired)
                throw new InvalidOperationException(
                    $"{server.UnavailableReason} The API tests must run here (CI or RESERVATIONS_TEST_REQUIRE_DB), " +
                    "so they fail instead of being skipped.");
            SkipReason = server.UnavailableReason;
            return;
        }

        _serverConnectionString = server.ConnectionString;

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
