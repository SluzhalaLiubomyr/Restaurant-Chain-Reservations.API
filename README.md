# Restaurant Chain Reservations API

ASP.NET Core (.NET 10) Web API with EF Core 10 and PostgreSQL 17. The design is in [PLAN.md](PLAN.md), and the phased plan is in [prd/restaurant-chain-reservations-api.md](prd/restaurant-chain-reservations-api.md).

## Run

```bash
docker compose up --build
```

- Swagger UI: http://localhost:8080/swagger
- PostgreSQL: `localhost:5432`, database `reservations`, user and password `postgres`

The API applies EF Core migrations at startup, so the schema is created on first start.

## Develop

```bash
dotnet build
dotnet test
dotnet run --project src/Reservations.Api      # needs Postgres on localhost:5432, e.g. `docker compose up db`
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

## Errors

Every error is returned as ProblemDetails:

| Status | Cause |
|---|---|
| 400 | Request validation failed |
| 404 | Entity not found |
| 409 | Unique, foreign-key or exclusion constraint violation, or a concurrency conflict |
| 422 | A business rule was broken |
