# MedSync API

MedSync is a multi-hospital clinical, pricing, payment, dispensing and fraud-review platform. The API enforces government price bands synchronously and sends pseudonymized events to a non-blocking risk-scoring pipeline.

## Architecture

- `Domain`: healthcare, commerce and oversight entities and invariants.
- `Application`: API contracts, MediatR commands/queries and service boundaries.
- `Infrastructure`: EF Core/PostgreSQL, Identity/JWT, workflow implementation, transactional outbox and risk scoring.
- `Api`: authenticated REST controllers, OpenAPI, Problem Details and health checks.

Hospital-owned records use a shared PostgreSQL schema and mandatory hospital query filters. Published price versions and all clinical, financial, review and audit records are never hard-deleted.

## Documentation

Detailed documentation is available in the [documentation index](docs/README.md):

- [Platform overview](docs/platform-overview.md)
- [Backend architecture](docs/backend.md)
- [Entities, tables and relationships](docs/entities-and-relationships.md)
- [Operational setup guide](docs/operational-setup-guide.md)
- [Postman collection guide](docs/postman-collection.md)
- [AI scoring service](docs/ai-scoring.md)
- [Integration guide](docs/integration-guide.md)

## Run locally

Requirements: .NET SDK 10 and Docker.

```bash
docker compose up -d postgres
dotnet run --project src/Api
```

Swagger is available at `http://localhost:5194/swagger`. Development seeding creates users for doctor, cashier, pharmacy, laboratory, hospital administrator, government reviewer and system administrator. Their shared development-only password is `MedSync-Dev-2026!`; never use this seed in a deployed environment.

## Risk scoring

`RiskScoring:Mode=Simulator` uses a deterministic local simulator and labels every explanation as simulated. Set the mode to `Http` and configure `RiskScoring:BaseUrl` to call a FastAPI service exposing `POST /v1/risk-scores`. Scoring failures are retried from the PostgreSQL outbox and never roll back patient care or payment workflows.

## Verification

```bash
dotnet test MedSync.slnx
dotnet list MedSync.slnx package --vulnerable --include-transitive
```

Integration tests use Testcontainers and therefore require Docker.
