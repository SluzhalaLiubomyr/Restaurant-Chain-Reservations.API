# Restaurant Chain Reservations API

ASP.NET Core (.NET 10) Web API with EF Core 10 and PostgreSQL 17. The design is in [PLAN.md](PLAN.md), and the phased plan is in [plans/restaurant-chain-reservations-api.md](plans/restaurant-chain-reservations-api.md).

## Run

```bash
docker compose up --build
```

- Admin web UI: http://localhost:3000 (`WEB_PORT`)
- Swagger UI: http://localhost:8080/swagger (Development and Staging only; turned off when `APP_ENV=Production`, see [Environments](#environments))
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

`-p` gives each environment its own containers and data volume. Give each environment its own `API_PORT`, `WEB_PORT` and `DB_PORT` if several run on one machine.

To migrate a database outside Compose, for example in a CI/CD deploy step, run the same image or build:

```bash
dotnet src/Reservations.Api/bin/Release/net10.0/Reservations.Api.dll --migrate-only   # with ConnectionStrings__Default and ASPNETCORE_ENVIRONMENT set
# or produce a reviewable SQL script:
dotnet ef migrations script --idempotent -p src/Reservations.Infrastructure -s src/Reservations.Infrastructure -o migrate.sql
```

To run migrations at startup in Staging as well, set `Database__MigrateOnStartup=true`.

## Develop

A setup script installs what you need and skips anything already there: the .NET 10+ SDK, Node.js 24+, Docker and the `dotnet-ef` tool. It then builds the solution, runs `npm ci` in `web/` and pulls `postgres:17`. Add the tests flag to run all the tests at the end:

```powershell
# Windows (uses winget)
powershell -ExecutionPolicy Bypass -File scripts\setup.ps1 -RunTests
```

```bash
# macOS (needs Homebrew) and Linux (apt, dnf, pacman or zypper; asks for sudo for system packages and Docker)
bash scripts/setup.sh --run-tests
```

On macOS and Linux, .NET goes into `~/.dotnet` and Node.js is installed with nvm, and both are added to your shell profile, so open a new terminal afterwards. On Linux it also installs `tzdata`: the domain needs the `Europe/Kyiv` time zone, and minimal images don't have it.

```bash
dotnet build
dotnet test
dotnet run --project src/Reservations.Api      # Development; needs Postgres on localhost:5432, e.g. `docker compose up db`
```

The API tests (`tests/Reservations.Api.Tests`) run the API in memory against a throwaway database, created and dropped on each run. They use the first Postgres server they find:

1. `RESERVATIONS_TEST_DB`, an Npgsql connection string without a database, when it is set;
2. the server at localhost:5432 (`docker compose up -d db`), when it answers;
3. otherwise a `postgres:17` container that the tests start themselves with [Testcontainers](https://dotnet.testcontainers.org/), when Docker is running. It is removed when the test run ends.

With no server at all, these tests are skipped on your machine. They fail instead when `CI=true` (set by GitHub Actions and most CI systems) or `RESERVATIONS_TEST_REQUIRE_DB=true`, so a green CI run means they really ran. [.github/workflows/ci.yml](.github/workflows/ci.yml) builds and tests the API and the web UI on every push to `main` and every pull request.

Add a migration:

```bash
dotnet ef migrations add <Name> -p src/Reservations.Infrastructure -s src/Reservations.Infrastructure -o Persistence/Migrations
```

## Web UI

The restaurant administrator UI lives in [web/](web) (React, TypeScript, Vite, Mantine, TanStack Query). Its PRD is [prd/prd-restaurant-admin-web-ui.md](prd/prd-restaurant-admin-web-ui.md) and its phased plan is [plans/restaurant-admin-web-ui.md](plans/restaurant-admin-web-ui.md).

The browser only calls `/api` on its own origin; the API has no CORS. In development the Vite dev server proxies `/api` to the API (http://localhost:5080, override with `API_URL`) and strips the prefix. In docker-compose the `web` service (nginx) serves the build and proxies `/api` to `api`.

```bash
cd web
npm install
npm run dev            # http://localhost:5173; needs the API running (`dotnet run --project src/Reservations.Api`)
npm test               # Vitest + React Testing Library + MSW
npm run build          # type-check and build to web/dist
npm run generate:api   # regenerate src/api/schema.d.ts from the running Development API's swagger.json
```

`src/api/schema.d.ts` is generated by openapi-typescript and committed. After changing the API contract, run the API and `npm run generate:api`; a breaking change then fails `npm run build`.

## Layout

| Project | Contents |
|---|---|
| `src/Reservations.Domain` | Entities, business rules, domain exceptions (no EF or ASP.NET dependencies) |
| `src/Reservations.Infrastructure` | `AppDbContext`, Fluent configurations, migrations |
| `src/Reservations.Api` | Controllers, request/response records, ProblemDetails error handling, Swagger |
| `tests/Reservations.Domain.Tests` | xUnit tests for the domain |
| `tests/Reservations.Api.Tests` | xUnit tests of HTTP responses, against a throwaway Postgres database |
| `web` | Admin web UI (React + Vite) and its nginx image |
| `scripts` | `seed.sql` (demo data) and `seed.sh` (the `seed` service entry point) |

## Errors

Every error is returned as ProblemDetails:

| Status | Cause |
|---|---|
| 400 | Request validation failed |
| 404 | Entity not found |
| 409 | Unique, foreign-key or exclusion constraint violation, or a concurrency conflict |
| 422 | A business rule was broken |
