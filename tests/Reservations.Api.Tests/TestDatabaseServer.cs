using Npgsql;
using Testcontainers.PostgreSql;

namespace Reservations.Api.Tests;

/// <summary>
/// Finds the PostgreSQL server the API tests run against, once per test run. In order:
/// <list type="number">
/// <item><c>RESERVATIONS_TEST_DB</c>, an Npgsql connection string without a database, when it is set;</item>
/// <item>the docker-compose <c>db</c> service on localhost:5432, when it answers;</item>
/// <item>a throwaway <c>postgres:17</c> container started with Testcontainers, when Docker is running.</item>
/// </list>
/// When none of them works, the tests are skipped on a developer machine but fail in CI (<c>CI=true</c>, which
/// GitHub Actions and most CI systems set) or when <c>RESERVATIONS_TEST_REQUIRE_DB=true</c>, so a green run
/// there always means the tests ran.
/// </summary>
internal static class TestDatabaseServer
{
    private const string LocalServer = "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    private static readonly Lazy<Task<Result>> Resolved = new(ResolveAsync);

    // Kept so the container lives until the test process exits; Testcontainers' Ryuk sidecar then removes it.
    private static PostgreSqlContainer? _container;

    /// <summary>The server's connection string, or why there is none.</summary>
    public sealed record Result(string? ConnectionString, string? UnavailableReason);

    public static Task<Result> GetAsync() => Resolved.Value;

    /// <summary>True when a missing database must fail the tests instead of skipping them.</summary>
    public static bool IsRequired =>
        IsTrue(Environment.GetEnvironmentVariable("RESERVATIONS_TEST_REQUIRE_DB")) ||
        IsTrue(Environment.GetEnvironmentVariable("CI"));

    private static async Task<Result> ResolveAsync()
    {
        if (Environment.GetEnvironmentVariable("RESERVATIONS_TEST_DB") is { Length: > 0 } configured)
        {
            return await CanConnectAsync(configured) is { } error
                ? new Result(null, $"RESERVATIONS_TEST_DB is set, but that server is not reachable ({error}).")
                : new Result(configured, null);
        }

        var localError = await CanConnectAsync(LocalServer);
        if (localError is null)
            return new Result(LocalServer, null);

        try
        {
            var container = new PostgreSqlBuilder("postgres:17").Build();
            await container.StartAsync();
            _container = container;
            return new Result(container.GetConnectionString(), null);
        }
        catch (Exception ex)
        {
            return new Result(null,
                $"PostgreSQL is not reachable on localhost:5432 ({localError}) and no container could be started " +
                $"({ex.GetType().Name}: {ex.Message}). Start Docker, run `docker compose up -d db`, " +
                "or set RESERVATIONS_TEST_DB.");
        }
    }

    /// <summary>Null when a connection opens, otherwise the error message.</summary>
    private static async Task<string?> CanConnectAsync(string connectionString)
    {
        try
        {
            await using var connection = new NpgsqlConnection(
                new NpgsqlConnectionStringBuilder(connectionString) { Timeout = 3 }.ConnectionString);
            await connection.OpenAsync();
            return null;
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or System.Net.Sockets.SocketException)
        {
            return ex.Message;
        }
    }

    private static bool IsTrue(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";
}
