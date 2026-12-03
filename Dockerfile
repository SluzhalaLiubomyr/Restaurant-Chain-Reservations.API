# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore first so the package layer is cached between code changes.
COPY Directory.Build.props ./
COPY src/Reservations.Domain/Reservations.Domain.csproj src/Reservations.Domain/
COPY src/Reservations.Infrastructure/Reservations.Infrastructure.csproj src/Reservations.Infrastructure/
COPY src/Reservations.Api/Reservations.Api.csproj src/Reservations.Api/
RUN dotnet restore src/Reservations.Api/Reservations.Api.csproj

COPY src/ src/
RUN dotnet publish src/Reservations.Api/Reservations.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Reservations.Api.dll"]
