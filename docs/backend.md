# MedSync backend architecture

## 1. Technology baseline

| Concern | Implementation |
| --- | --- |
| Runtime | .NET 10 / ASP.NET Core |
| API style | Versioned REST controllers under `/api/v1` |
| Application dispatch | MediatR commands and queries |
| Persistence | Entity Framework Core 10 with PostgreSQL/Npgsql |
| Authentication | ASP.NET Core Identity and signed JWT bearer tokens |
| Authorization | Role attributes plus workflow-level tenant and separation-of-duties checks |
| Background processing | ASP.NET Core hosted service polling a PostgreSQL transactional outbox |
| AI integration | FastAPI-compatible HTTP client or deterministic local simulator |
| API description | OpenAPI/Swagger |
| Error format | RFC 7807 Problem Details |
| Tests | xUnit v3, EF Core InMemory, architecture tests and PostgreSQL Testcontainers |

## 2. Solution structure

```text
MedSync.slnx
├── src
│   ├── Domain
│   │   ├── Common.cs
│   │   ├── Clinical.cs
│   │   ├── Commerce.cs
│   │   └── Oversight.cs
│   ├── Application
│   │   ├── Contracts.cs
│   │   └── UseCases.cs
│   ├── Infrastructure
│   │   ├── AuthService.cs
│   │   ├── CurrentUser.cs
│   │   ├── DependencyInjection.cs
│   │   ├── DevelopmentSeeder.cs
│   │   ├── MedSyncService.cs
│   │   ├── Persistence.cs
│   │   ├── Persistence/Migrations
│   │   └── RiskScoring.cs
│   └── Api
│       ├── Controllers
│       ├── ApiExceptionHandler.cs
│       ├── DatabaseHealthCheck.cs
│       ├── Program.cs
│       └── appsettings.json
└── tests
    ├── UnitTests
    ├── IntegrationTests
    └── ArchitectureTests
```

The dependency direction is inward:

```mermaid
flowchart LR
    Api["MedSync.Api"] --> Application["MedSync.Application"]
    Api --> Infrastructure["MedSync.Infrastructure"]
    Infrastructure --> Application
    Infrastructure --> Domain["MedSync.Domain"]
    Application --> Domain
    Domain --> Runtime[".NET runtime only"]
```

- `Domain` defines entities, states and role names without depending on EF Core or ASP.NET Core.
- `Application` owns public contracts, service boundaries and MediatR request types.
- `Infrastructure` implements persistence, authentication, tenant resolution, workflow policy and external scoring.
- `Api` owns HTTP transport, authorization attributes, middleware, health endpoints and Swagger.

Architecture tests enforce that Domain does not reference outer layers and Application does not reference Infrastructure or API.

## 3. Request processing

```mermaid
sequenceDiagram
    participant Client
    participant Middleware as "ASP.NET middleware"
    participant Controller
    participant MediatR
    participant Service as "MedSyncService"
    participant EF as "MedSyncDbContext"
    participant PostgreSQL

    Client->>Middleware: "HTTP request + bearer token"
    Middleware->>Middleware: "Correlation ID, authentication, authorization"
    Middleware->>Controller: "Validated request"
    Controller->>MediatR: "Command or query"
    MediatR->>Service: "Application operation"
    Service->>Service: "Role, tenant, state and fraud rules"
    Service->>EF: "Read/change aggregates"
    EF->>PostgreSQL: "Atomic SaveChanges transaction"
    PostgreSQL-->>EF: "Committed records"
    EF-->>Controller: "Typed result"
    Controller-->>Client: "JSON + X-Correlation-ID"
```

Controllers remain thin. Workflow rules are enforced inside `MedSyncService`, so they are not bypassed when a use case is invoked outside a controller test.

## 4. Domain model

### 4.1 Identity and tenancy

| Entity | Responsibility |
| --- | --- |
| `ApplicationUser` | Identity credentials, account status and display name. |
| `Organization` | Hospital, government agency, insurer or supplier tenant. |
| `Hospital` | Hospital context, geography, facility level and time zone. |
| `UserMembership` | Connects a user to an organization/hospital and stores active roles for that membership. |
| `RefreshTokenRecord` | Hashed rotating refresh token, family, tenant context and revocation chain. |
| `GovernmentAccessGrant` | Time-limited permission for one reviewer, patient and review case. |

### 4.2 Clinical

| Entity | Responsibility |
| --- | --- |
| `Patient` | Platform identity and demographic record. |
| `PatientHospitalRecord` | Hospital-specific MRN linked to the platform patient. |
| `Encounter` | Patient visit, attending doctor, reason, priority and status. |
| `Diagnosis` | Code, description, primary flag and recording doctor. |
| `TestOrder` / `TestResult` | Ordered diagnostic test and its structured/textual result. |
| `Prescription` / `PrescriptionLine` | Submitted clinical order tied to national catalogue items. |

### 4.3 Pricing, billing and pharmacy

| Entity | Responsibility |
| --- | --- |
| `CatalogueItem` | National medicine or medical-supply identity. |
| `PriceBand` | Government-approved effective-dated price range and version. |
| `Invoice` / `InvoiceLine` | Patient charge derived from a prescription with a price-band snapshot. |
| `PriceExceptionRequest` | Cashier request and government decision for an above-ceiling line. |
| `Payment` / `PaymentAllocation` | Immutable payment evidence and invoice allocation. |
| `InventoryBatch` | Item batch, expiry, on-hand quantity and optimistic concurrency version. |
| `StockTransaction` | Immutable quantity movement linked to a business reference. |
| `Dispense` / `DispenseLine` | Actual invoice quantities issued from named batches. |
| `CreditNote` / `Refund` | Financial correction and settlement lifecycle for undispensed value. |

### 4.4 Oversight

| Entity | Responsibility |
| --- | --- |
| `Complaint` | Patient-reported concern linked optionally to a hospital and invoice. |
| `RuleFinding` | Deterministic policy result, severity and blocking flag. |
| `OutboxMessage` | Durable request for non-blocking risk scoring. |
| `RiskAssessment` | Score, model identity, reasons, confidence and correlation metadata. |
| `ReviewCase` | Human investigation status, assignment and final outcome. |
| `AuditEvent` | Append-only record of user, action, entity, tenant and correlation ID. |

### 4.5 Simplified relationship model

```mermaid
erDiagram
    ORGANIZATION ||--o{ HOSPITAL : owns
    ORGANIZATION ||--o{ USER_MEMBERSHIP : contains
    HOSPITAL ||--o{ USER_MEMBERSHIP : assigns
    PATIENT ||--o{ PATIENT_HOSPITAL_RECORD : has
    HOSPITAL ||--o{ PATIENT_HOSPITAL_RECORD : registers
    PATIENT ||--o{ ENCOUNTER : receives
    ENCOUNTER ||--o{ DIAGNOSIS : contains
    ENCOUNTER ||--o{ TEST_ORDER : requests
    TEST_ORDER ||--o| TEST_RESULT : produces
    ENCOUNTER ||--o{ PRESCRIPTION : produces
    PRESCRIPTION ||--|{ PRESCRIPTION_LINE : contains
    CATALOGUE_ITEM ||--o{ PRESCRIPTION_LINE : identifies
    CATALOGUE_ITEM ||--o{ PRICE_BAND : priced_by
    PRESCRIPTION ||--o| INVOICE : billed_as
    INVOICE ||--|{ INVOICE_LINE : contains
    PRICE_BAND ||--o{ INVOICE_LINE : snapshotted_by
    INVOICE ||--o{ PAYMENT : paid_by
    INVOICE ||--o{ DISPENSE : fulfilled_by
    DISPENSE ||--|{ DISPENSE_LINE : contains
    INVENTORY_BATCH ||--o{ DISPENSE_LINE : supplies
    INVOICE ||--o{ CREDIT_NOTE : corrected_by
    CREDIT_NOTE ||--o| REFUND : creates
    REVIEW_CASE ||--o{ GOVERNMENT_ACCESS_GRANT : authorizes
```

## 5. Persistence and tenancy

### 5.1 PostgreSQL schema

All application and Identity tables use the `medsync` PostgreSQL schema. The initial migration is located under `src/Infrastructure/Persistence/Migrations`.

All application IDs are UUIDs. Money uses signed 64-bit minor units, for example `520000` means NGN 5,200.00 when the currency has two decimal places. Times use `DateTimeOffset` and are persisted in UTC. Dates that do not represent an instant, such as birth and expiry dates, use `DateOnly`.

### 5.2 Shared-schema tenant filter

Hospital-owned entities inherit `HospitalEntity` and contain both `OrganizationId` and `HospitalId`. `MedSyncDbContext` applies a global query filter:

- a request with a `hospital_id` claim can read only matching records;
- a national/system request without a hospital claim is not automatically filtered;
- cross-hospital capabilities are therefore restricted by explicit service methods and role checks.

Global filters cover patient-hospital records, encounters, diagnoses, tests, prescriptions, invoices, payments, inventory, dispensing, credit notes and refunds. Queries that deliberately use `IgnoreQueryFilters` must first establish ownership or privileged access in application code.

### 5.3 Immutability and concurrency

- No domain entity may be hard-deleted through `SaveChanges`.
- Audit events cannot be updated.
- A published price band can only transition prospectively to `Expired`; its pricing fields cannot change.
- Inventory batches use an optimistic concurrency version. Concurrent updates produce HTTP `409` with code `inventory_concurrency` rather than silently creating negative stock.
- A single EF Core `SaveChanges` call is transactional. Business data, audit records, findings and outbox messages created by one workflow commit together.

## 6. Authentication and authorization

### 6.1 Password policy

Identity requires:

- at least 10 characters;
- uppercase and lowercase characters;
- a digit;
- a non-alphanumeric character;
- unique email addresses;
- lockout after five failed access attempts.

### 6.2 Access tokens

JWT access tokens include:

- standard name identifier, email, display name and token ID;
- `organization_id` when operating in an organization;
- `hospital_id` when operating in a hospital;
- one role claim for every active role in the selected membership.

Default lifetime is 15 minutes with a 30-second validation clock skew.

### 6.3 Multi-organization login

`POST /api/v1/auth/login` accepts an optional `organizationId`:

- no membership: Identity roles are used, as with a platform patient or system administrator;
- exactly one active membership: it is selected automatically;
- multiple active memberships: the client must provide a valid organization ID;
- the returned token represents one active organization/hospital context.

### 6.4 Refresh rotation

Refresh tokens are random 64-byte values returned only to the client. PostgreSQL stores their SHA-256 hashes, not the raw values. A successful refresh:

1. revokes the presented record;
2. creates a replacement in the same token family;
3. returns a new access/refresh pair.

Reusing a revoked token revokes every still-active token in the family and returns `401 refresh_reuse`.

## 7. Workflow controls

### 7.1 Separation of duties

The service compares the acting user ID with recorded workflow actors:

- attending doctor only: diagnosis, test order, prescription and encounter completion;
- doctor cannot invoice or receive payment for their encounter;
- doctor and invoice-creating cashier cannot dispense that invoice.

This is stronger than checking role names alone and remains effective when one person has multiple assigned roles.

### 7.2 Price validation

Invoice creation requires every prescription line once and only once. Each line stores its price resolution snapshot. A line above the maximum creates `PRICE_ABOVE_APPROVED_MAX`, marks the invoice `PriceReviewRequired` and blocks payment. A below-range line creates non-blocking `PRICE_BELOW_APPROVED_MIN` evidence.

### 7.3 Dispensing reconciliation

Dispensing requires full payment or recorded insurer authorization. Batch/item identity, expiry, stock and accumulated quantity are validated. Finalization calculates all remaining invoiced units. Any positive undispensed value creates:

- a credit note;
- a pending refund;
- an adjusted invoice;
- a non-blocking `BILLED_NOT_DISPENSED` finding.

## 8. API infrastructure

### 8.1 Middleware order

The API configures:

1. forwarded headers;
2. exception handling;
3. request/response correlation IDs;
4. Swagger;
5. HTTPS redirection;
6. CORS;
7. rate limiting;
8. authentication;
9. authorization;
10. controllers and health endpoints.

The client may send `X-Correlation-ID`; otherwise the API generates one. The value is returned in the response header and included in Problem Details.

### 8.2 Errors

Expected workflow failures use `MedSyncException` with a stable code and HTTP status. Unexpected errors are logged with their correlation ID and return a generic HTTP 500 response without a stack trace.

Representative codes include:

| Code | Typical HTTP status | Meaning |
| --- | --- | --- |
| `invalid_credentials` | 401 | Email/password validation failed. |
| `invalid_refresh_token` | 401 | Refresh token was not found. |
| `refresh_reuse` | 401 | A rotated token was reused and its family was revoked. |
| `forbidden` | 403 | Role, tenant or separation-of-duties policy denied the action. |
| `not_found` | 404 | Requested resource was unavailable in the permitted scope. |
| `conflict` | 409 | Current aggregate state does not permit the action. |
| `inventory_concurrency` | 409 | Stock changed concurrently. |
| `price_band_missing` | 422 | No published price applies to the supplied context. |
| `price_review_required` | 422 | Payment is blocked by an unresolved price ceiling violation. |
| `payment_required` | 422 | Invoice is not fully authorized for dispensing. |

## 9. Configuration

Configuration is loaded from standard ASP.NET Core providers. Production secrets should be supplied through environment variables, a secret manager or a mounted protected configuration provider.

| Key | Purpose | Default |
| --- | --- | --- |
| `ConnectionStrings:MedSync` | PostgreSQL connection string. | Local `medsync` database. |
| `Jwt:Issuer` | Expected access-token issuer. | `MedSync` |
| `Jwt:Audience` | Expected access-token audience. | `MedSync.Client` |
| `Jwt:SigningKey` | HMAC signing secret; must be at least 32 bytes. | Non-production placeholder. |
| `Jwt:AccessTokenMinutes` | Access-token lifetime. | `15` |
| `Jwt:RefreshTokenDays` | Refresh-token lifetime. | `7` |
| `RiskScoring:Mode` | `Simulator` or `Http`. | `Simulator` |
| `RiskScoring:BaseUrl` | FastAPI scoring-service origin. | `http://localhost:8000` |
| `RiskScoring:ReviewThreshold` | Score at which an open review is created. | `0.75` |
| `Cors:AllowedOrigins` | Browser origins allowed to call the API. | `http://localhost:5173` |
| `Seed:Enabled` | Create development organizations, users, prices and inventory. | `false` (`true` in Development). |
| `Seed:Password` | Shared development-only seed password. | Development value only. |

Environment variable names use double underscores, for example `Jwt__SigningKey` and `ConnectionStrings__MedSync`.

## 10. Database lifecycle

Restore the local EF tool and create/update the database:

```bash
dotnet tool restore
dotnet ef database update --project src/Infrastructure --startup-project src/Api
```

Create a migration after an intentional model change:

```bash
dotnet ef migrations add DescriptiveName \
  --project src/Infrastructure \
  --startup-project src/Api \
  --output-dir Persistence/Migrations
```

Verify that code and migrations are synchronized:

```bash
dotnet ef migrations has-pending-model-changes \
  --project src/Infrastructure \
  --startup-project src/Api
```

The API applies pending migrations during startup. For a scaled production deployment, prefer a single controlled migration job before starting multiple API replicas.

The EF design-time factory reads the same `src/Api/appsettings.json`, environment-specific JSON file and environment-variable overrides as the application. It does not maintain a separate hard-coded database login.

## 11. Development seed

Development seeding creates:

- National Price Authority;
- Federal Medical Centre, Abuja;
- system administrator, government reviewer, doctor, cashier, pharmacy, laboratory and hospital-administrator users;
- three catalogue items and FCT tertiary-hospital price bands;
- corresponding inventory batches.

Seed credentials are documented in the root README for local development only. Disable seeding outside disposable development/test environments.

## 12. Testing and quality gates

```bash
dotnet build MedSync.slnx --no-restore
dotnet test MedSync.slnx --no-build --no-restore
dotnet format MedSync.slnx --verify-no-changes --no-restore
dotnet list MedSync.slnx package --vulnerable --include-transitive
git diff --check
```

Test coverage currently includes:

- price-band specificity;
- case-level separation of duties;
- exact partial-dispense refund calculation;
- hospital query-filter isolation;
- deterministic simulator labelling;
- refresh-token reuse detection;
- retained outbox messages after AI failure;
- architecture dependency rules;
- a Testcontainers PostgreSQL journey covering registration, rotation, clinical creation, price enforcement and payment blocking.

The integration test requires a running Docker engine and skips when Docker is unavailable.

## 13. Health and operations

| Endpoint | Purpose |
| --- | --- |
| `GET /health/live` | Process liveness; does not check dependencies. |
| `GET /health/ready` | Readiness including PostgreSQL connectivity. |
| `GET /swagger` | Interactive development API documentation. |

Operational alerts should cover readiness failures, repeated authentication failures, outbox age/attempt count, HTTP scoring failures, pending refunds, unresolved high-severity findings and inventory concurrency conflicts.

## 14. Current engineering limitations

The first slice intentionally does not yet include:

- email/SMS delivery for staff invitations or password recovery;
- multifactor authentication and external identity federation;
- a durable broker beyond the PostgreSQL outbox;
- separate read models for large national analytics workloads;
- live payment-gateway webhooks;
- insurer claims adjudication and supplier procurement;
- object storage for clinical documents;
- automated retention/archival jobs;
- a trained fraud model.

These are extension points, not substitutes for the controls already implemented.

## 15. Related documentation

- [Platform overview](platform-overview.md)
- [AI scoring service](ai-scoring.md)
- [Integration guide](integration-guide.md)
