# AFISOL HiveP (.NET 8 Clean Architecture)

Integrated Real-Time Chat (SignalR + BOB Agent) & Agent-Based Task Management Solution.

## Structure
- `src/HiveP.Domain` — Core entities (`User` with `IsAgent`, `Chat`, `ChatMember`, `Message` with monotonic `Sequence`, `Attachment`, `BobAnalysis`, `ProjectTask`)
- `src/HiveP.Application` — `IChatHub`, `IBobAgentService`, `IChatStore`, and DTOs
- `src/HiveP.Infrastructure` — Phase 1 `InMemoryChatStore` (ready for EF Core 8 + PostgreSQL 16) & `BobAgentService`
- `src/HiveP.Api` — ASP.NET Core 8 Web API & SignalR `ChatHub` (`/hubs/chat`)
- `src/HiveP.Worker` — Background worker host for Hangfire/MassTransit attachment & BOB pipelines
- `deploy/docker-compose.yml` — PostgreSQL 16, Redis 7, MinIO, and Seq

## Run Locally
```powershell
dotnet build AfisolHiveP.sln
dotnet run --project src/HiveP.Api/HiveP.Api.csproj
```
