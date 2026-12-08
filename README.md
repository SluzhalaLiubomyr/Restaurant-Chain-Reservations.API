# Restaurant Chain Reservations API

ASP.NET Core (.NET 10) Web API with EF Core 10 and PostgreSQL 17. The design is in [PLAN.md](PLAN.md), and the phased plan is in [prd/restaurant-chain-reservations-api.md](prd/restaurant-chain-reservations-api.md).

## Run

```bash
docker compose up --build
```

- Swagger UI: http://localhost:8080/swagger
- PostgreSQL: `localhost:5432`, database `reservations_dev`, user and password `postgres`

A one-shot `migrate` container applies EF Core migrations before the API starts. A one-shot `seed` container then fills an empty Development database with demo data ([scripts/seed.sql](scripts/seed.sql)): 20 restaurants, 500 tables, 240 employees, 800 menu items, 50,000 customers, 300,000 reservations over the past year and the next 30 days, and a Closed order for every Completed reservation. It takes about 30 seconds, prints the row counts and exits. If the database already has restaurants, it prints that it is skipping. To start again from scratch, run `docker compose down -v`, which deletes the database volume.

Run the seed by hand against any migrated database: `psql -h localhost -U postgres -d reservations_dev -f scripts/seed.sql`. Staging is seeded only with `SEED_DATABASE=true`, and Production never is.

## Environments

There are three environments: `Development`, `Staging` and `Production`. `ASPNETCORE_ENVIRONMENT` selects one, and each has its own database.

| | Development | Staging | Production |
|---|---|---|---|
| Settings | `appsettings.Development.json` | `appsettings.Staging.json` | `appsettings.Production.json` |
| Database | `reservations_dev` on localhost | `reservations_staging` | `reservations` (own server) |
| Connection string | in `appsettings.Development.json` | `ConnectionStrings__Default` env var | `ConnectionStrings__Default` env var |
| Migrations | at API startup | `--migrate-only` deploy step | `--migrate-only` deploy step |
| Swagger | on | on | off |

`appsettings.json` has no connection string. If an environment has none configured, the API refuses to start instead of connecting to the wrong database. Never commit Staging or Production passwords.

Run Staging or Production with Docker Compose:

```bash
cp .env.example .env.staging          # fill in real values; .env.* files are git-ignored
docker compose --env-file .env.staging -p reservations-staging up -d --build
```

`-p` gives each environment its own containers and data volume. Give each environment its own `API_PORT` and `DB_PORT` if several run on one machine.

To migrate a database outside Compose, for example in a CI/CD deploy step, run the same image or build:

```bash
dotnet src/Reservations.Api/bin/Release/net10.0/Reservations.Api.dll --migrate-only   # with ConnectionStrings__Default and ASPNETCORE_ENVIRONMENT set
# or produce a reviewable SQL script:
dotnet ef migrations script --idempotent -p src/Reservations.Infrastructure -s src/Reservations.Infrastructure -o migrate.sql
```

To run migrations at startup in Staging as well, set `Database__MigrateOnStartup=true`.

## Develop

```bash
dotnet build
dotnet test
dotnet run --project src/Reservations.Api      # Development; needs Postgres on localhost:5432, e.g. `docker compose up db`
```

Add a migration:

```bash
dotnet ef migrations add <Name> -p src/Reservations.Infrastructure -s src/Reservations.Infrastructure -o Persistence/Migrations
```

## Layout

| Project | Contents |
|---|---|
| `src/Reservations.Domain` | Entities, business rules, domain exceptions (no EF or ASP.NET dependencies) |
| `src/Reservations.Infrastructure` | `AppDbContext`, Fluent configurations, migrations |
| `src/Reservations.Api` | Controllers, request/response records, ProblemDetails error handling, Swagger |
| `tests/Reservations.Domain.Tests` | xUnit tests for the domain |
| `scripts` | `seed.sql` (demo data) and `seed.sh` (the `seed` service entry point) |

## Errors

Every error is returned as ProblemDetails:

| Status | Cause |
|---|---|
| 400 | Request validation failed |
| 404 | Entity not found |
| 409 | Unique, foreign-key or exclusion constraint violation, or a concurrency conflict |
| 422 | A business rule was broken |
