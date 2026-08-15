# MedSync documentation

This directory is the technical and product documentation hub for the MedSync platform.

## Documentation map

| Guide | Audience | Purpose |
| --- | --- | --- |
| [Platform overview](platform-overview.md) | Product owners, bootcamp reviewers, hospital leaders, government stakeholders and engineers | Explains the problem, platform boundaries, users, care journey, fraud controls, privacy model and expected impact. |
| [Backend architecture](backend.md) | Backend engineers, architects, security reviewers and operators | Documents the .NET solution, domain model, tenancy, authentication, persistence, workflows, configuration, migrations and testing. |
| [AI scoring service](ai-scoring.md) | AI/ML engineers, backend engineers, investigators and model-risk reviewers | Defines where AI is used, the HTTP contract, outbox delivery, simulator, model lifecycle, monitoring and human-review safeguards. |
| [Integration guide](integration-guide.md) | Frontend, mobile, FastAPI and external-system engineers | Provides setup instructions, API conventions, endpoint catalogue, authentication flow, request examples and an end-to-end integration journey. |

## Reading order

New contributors should read the guides in this order:

1. [Platform overview](platform-overview.md)
2. [Backend architecture](backend.md)
3. [Integration guide](integration-guide.md)
4. [AI scoring service](ai-scoring.md)

## Sources of truth

The documentation describes the implementation in this repository. When maintaining it, keep these sources synchronized:

- REST routes: `src/Api/Controllers`
- Request and response contracts: `src/Application/Contracts.cs`
- Workflow policy: `src/Infrastructure/MedSyncService.cs`
- Persistence model: `src/Infrastructure/Persistence.cs`
- AI delivery and scoring: `src/Infrastructure/RiskScoring.cs`
- Runtime configuration: `src/Api/appsettings.json`
- Database migrations: `src/Infrastructure/Persistence/Migrations`

Swagger remains the machine-generated source for the currently running HTTP surface at `/swagger`.
