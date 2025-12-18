# Idempotency + ETag Template (.NET 8 + Aspire)

This project demonstrates an Idempotent API with ETag support, using **.NET Aspire** for orchestration.

## Architecture

- **AppHost**: Orchestrates the application and infrastructure (Postgres, Redis).
- **Api**: The main Web API with idempotency logic.
- **ServiceDefaults**: Shared configuration for OpenTelemetry, Health Checks, etc.
- **Infrastructure**:
  - PostgreSQL (Application Data)
  - Redis (Idempotency Cache & Distributed Cache)

## Quick start

### Prerequisites
- .NET 8 SDK
- Docker Desktop (running)
- .NET Aspire Workload (`dotnet workload install aspire`)

### Running the App

1. Run the AppHost project:
   ```bash
   dotnet run --project src/AppHost/AppHost.csproj
   ```

### Running in Visual Studio
1. Open `AspireIdempotency.sln` in Visual Studio 2022 (Version 17.9 or later required for Aspire).
2. Right-click the `AppHost` project and select **Set as Startup Project**.
3. Press **F5** or click the **Start** button.
4. The Aspire Dashboard will launch in your browser.
2. Open the **Aspire Dashboard** URL displayed in the console (typically `http://localhost:18888`).
3. From the dashboard, you can access the **Api** endpoint (e.g., `http://localhost:5xxx`).

### Database Migrations
The Postgres container is ephemeral by default in this setup (unless configured with a volume in AppHost, which it is).
To apply migrations:
1. Ensure the app is running (so Postgres is up).
2. From `src/Api`, run:
   ```bash
   dotnet ef database update
   ```
   *Note: You might need to adjust the connection string or use `dotnet ef` with the running container's port if running from outside the Aspire network. However, for local dev, Aspire usually exposes ports to localhost.*

## How to test idempotency

1. Generate a UUID as `Idempotency-Key`.
2. `POST /orders` with header `Idempotency-Key: <uuid>` and body.
3. Repeat the same `POST` with same key — server responds with cached response and does not create a second order.

## Notes

- **Aspire Dashboard**: Provides real-time logs, traces, and metrics for all services.
- **Service Discovery**: The API connects to `db` and `redis` using Aspire service discovery names, not hardcoded connection strings.
