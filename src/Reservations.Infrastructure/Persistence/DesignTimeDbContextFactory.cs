using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Reservations.Infrastructure.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c> to build migrations; no database connection is opened.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDbContext(options,
            "Host=localhost;Port=5432;Database=reservations;Username=postgres;Password=postgres");
        return new AppDbContext(options.Options);
    }
}
