using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Reservations.Api.ErrorHandling;
using Reservations.Api.OpenApi;
using Reservations.Application;
using Reservations.Infrastructure;
using Reservations.Infrastructure.Persistence;

// `--migrate-only` applies pending migrations and exits: the deployment step for Staging/Production.
const string MigrateOnlyArg = "--migrate-only";
var migrateOnly = args.Contains(MigrateOnlyArg);

var builder = WebApplication.CreateBuilder(args.Where(a => a != MigrateOnlyArg).ToArray());

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        $"Connection string 'Default' is not configured for environment '{builder.Environment.EnvironmentName}'. " +
        "Set it in appsettings.Development.json (local) or the ConnectionStrings__Default environment variable.");

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddApplication();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = ctx =>
        ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Restaurant Chain Reservations API",
        Version = "v1",
        Description = "Reservations, orders and reports for a restaurant chain. Times are Europe/Kyiv local time; money is UAH.",
    });
    options.MapType<TimeOnly>(() => new OpenApiSchema
    {
        Type = JsonSchemaType.String,
        Format = "time",
        Example = JsonValue.Create("18:00"),
    });

    // Precise contract for generated clients (web/): non-nullable C# members are non-nullable in the
    // schema, and every response property is required.
    options.SupportNonNullableReferenceTypes();
    options.SchemaFilter<ResponsePropertiesRequiredFilter>();

    var xmlFile =$"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFile));
    // The request and response contracts are in Reservations.Application, so their descriptions are in its XML file.
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "Reservations.Application.xml"));
});

var app = builder.Build();

if (migrateOnly)
{
    await MigrateDatabaseAsync(app);
    return;
}

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
    await MigrateDatabaseAsync(app);

app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Restaurant Chain Reservations API v1"));
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.MapControllers();

app.Run();

static async Task MigrateDatabaseAsync(WebApplication app)
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    const int maxAttempts = 10;

    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
            logger.LogInformation("Database schema is up to date");
            return;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(ex, "Migration attempt {Attempt}/{Max} failed; retrying in 3 s", attempt, maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}

/// <summary>Entry point; public so integration tests can reference it.</summary>
public partial class Program;
