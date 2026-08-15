# MedSync operational setup guide

## 1. Purpose

This guide explains how to prepare, configure, onboard and validate a MedSync installation across its different actors. It covers:

- technical platform installation;
- initial privileged-account bootstrap;
- government catalogue and price governance;
- hospital and staff onboarding;
- clinical, billing, pharmacy and patient readiness;
- AI scoring and fraud-review readiness;
- go-live validation and recurring operational responsibilities.

Use this guide for a local demonstration, staging deployment or production-readiness exercise. Production deployment additionally requires the organization's approved infrastructure, identity, privacy, security, backup and incident-response standards.

## 2. Actors and setup ownership

| Actor | Setup responsibility | Operational responsibility |
| --- | --- | --- |
| Technical operator / DevOps | PostgreSQL, API configuration, secrets, migrations, monitoring, backups and AI connectivity. | Availability, deployment, recovery, logs, outbox health and security patching. |
| System Admin | Bootstrap organizations and initial hospital administration. | Platform-level organization governance and authorized audit access. |
| Government Reviewer | Maintain the national catalogue and approved price bands. | Decide price exceptions and investigate permitted national review cases. |
| Hospital Admin | Onboard hospital staff and validate local access. | Staff lifecycle, hospital review cases, privacy grants and hospital audit. |
| Doctor | Validate clinical catalogue access and care workflow. | Patient registration, encounters, diagnoses, tests and prescriptions. |
| Laboratory | Validate test-result access. | Record test results for ordered tests. |
| Cashier | Validate price resolution and financial workflow. | Create invoices, correct/escalate prices, record payments and settle refunds. |
| Pharmacy | Validate inventory and dispensing access. | Select batches, dispense paid/authorized items and reconcile partial fulfillment. |
| Patient | Create or activate a portal identity. | View own data, invoices and refunds, and submit complaints. |
| Fraud investigator / reviewer | Validate review evidence and privacy restrictions. | Investigate rule/AI findings and record a human outcome. |

One person may hold multiple roles in the platform, but MedSync still prevents the same user from prescribing, billing or dispensing the same encounter where separation of duties applies. For a realistic setup, assign these duties to different accounts.

## 3. Required setup order

The order matters because later actors depend on records created by earlier actors.

```mermaid
flowchart TD
    A["1. Technical platform and PostgreSQL"] --> B["2. Initial System Admin bootstrap"]
    B --> C["3. Government and hospital organizations"]
    C --> D["4. Government Reviewer and Hospital Admin"]
    D --> E["5. National catalogue and published price bands"]
    D --> F["6. Doctors, Laboratory, Cashiers and Pharmacy staff"]
    E --> G["7. Hospital inventory batches"]
    F --> H["8. Clinical and financial smoke journey"]
    G --> H
    H --> I["9. Patient portal, fraud review and audit validation"]
    I --> J["10. Go-live approval and recurring operations"]
```

Do not begin billing validation until applicable price bands are published. Do not begin dispensing validation until stock batches exist and the invoice is paid or insurer-authorized.

## 4. Before installation

Agree the following before changing configuration or importing data:

### 4.1 Platform decisions

- deployment environment names, such as development, staging and production;
- public API and frontend URLs;
- PostgreSQL host, database, owner and backup policy;
- approved secret store and key-rotation procedure;
- log destination, retention period and alerting owner;
- whether AI runs in `Simulator` or external `Http` mode;
- permitted CORS frontend origins;
- data residency, privacy and audit-retention requirements.

### 4.2 Government reference data

- national organization code and authorized reviewers;
- medicine and supply coding standard;
- currency and minor-unit convention;
- state, local-government-area, facility-level and payer classifications;
- price approval, publication, expiry and exception procedures.

### 4.3 Hospital onboarding data

- legal organization and facility names;
- globally unique organization/hospital code;
- state code, local-government area, facility level and time zone;
- first Hospital Admin;
- staff roster, email addresses and role assignments;
- initial inventory items, batches, quantities and expiry dates.

Use non-production sample data for demonstrations. Do not place real patient information in development or shared testing environments.

## 5. Technical installation

### 5.1 Prerequisites

- .NET SDK 10;
- PostgreSQL 17 or a compatible supported PostgreSQL version;
- access to a secure secret-management mechanism;
- Docker only when using the provided local containers;
- Postman when using the supplied test collection.

Redis is optional in the first production slice. The fraud-event queue is the PostgreSQL transactional outbox, not Redis.

### 5.2 Configure PostgreSQL

If PostgreSQL is already running, create or select a dedicated database and login. Grant the migration identity permission to create the `medsync` schema and its objects.

Provide the connection at runtime rather than committing a password:

```bash
export ConnectionStrings__MedSync='Host=localhost;Port=5432;Database=medsync;Username=YOUR_USER;Password=YOUR_PASSWORD'
```

For the repository-managed local database instead:

```bash
docker compose up -d postgres
```

The credentials in `docker-compose.yml` and the credentials supplied to the API must match. An existing PostgreSQL volume retains the password used when that volume was first initialized; changing the Compose environment later does not change the database user's password.

### 5.3 Configure application secrets

At minimum, set:

```bash
export Jwt__Issuer='MedSync'
export Jwt__Audience='MedSync.Client'
export Jwt__SigningKey='REPLACE_WITH_A_LONG_RANDOM_SECRET_FROM_YOUR_SECRET_STORE'
export Cors__AllowedOrigins__0='https://YOUR-FRONTEND'
```

The JWT signing key must be at least 32 bytes and must differ by environment. Never reuse development passwords, database credentials or signing keys in staging or production.

Useful risk-scoring settings are:

```bash
export RiskScoring__Mode='Simulator'
export RiskScoring__ReviewThreshold='0.75'
```

For an external FastAPI scorer:

```bash
export RiskScoring__Mode='Http'
export RiskScoring__BaseUrl='https://YOUR-SCORING-SERVICE'
```

### 5.4 Apply migrations

From the repository root:

```bash
dotnet tool restore
dotnet ef database update --project src/Infrastructure --startup-project src/Api
```

Confirm the command reports the target migration as applied. The EF design-time factory reads the same layered application configuration, including `ConnectionStrings__MedSync`.

For production, migrations should run as a controlled deployment job with backup, approval and rollback planning. Avoid granting everyday API credentials broader schema-change permission than required.

### 5.5 Start and verify the API

```bash
dotnet run --project src/Api --launch-profile http
```

Verify:

| Check | Local URL | Expected result |
| --- | --- | --- |
| Liveness | `http://localhost:5194/health/live` | HTTP 200 when the process is running. |
| Readiness | `http://localhost:5194/health/ready` | HTTP 200 when PostgreSQL is reachable. |
| Swagger | `http://localhost:5194/swagger` | MedSync v1 API documentation loads. |

Liveness intentionally does not check PostgreSQL. Use readiness to decide whether the instance should receive traffic.

## 6. Initial identity bootstrap

### 6.1 Why bootstrap is required

The first System Admin cannot be created through `POST /api/v1/organizations`, because that endpoint already requires a System Admin token. Similarly, the hospital staff-invitation endpoint does not create `SystemAdmin` or `GovernmentReviewer` roles.

Therefore, initial privileged identities must be created through a controlled bootstrap mechanism. The current first slice supplies `DevelopmentSeeder` for local/demo use; a production-grade one-time bootstrap command or enterprise identity integration is still required before a production launch.

### 6.2 Local development bootstrap

The development seeder can create:

- required Identity roles;
- National Price Authority and one demonstration hospital;
- System Admin, Government Reviewer, Doctor, Cashier, Pharmacy, Laboratory and Hospital Admin accounts;
- demonstration catalogue items, published price bands and inventory batches.

Current implementation note: the call to `InitializeDatabaseAsync` in `src/Api/Program.cs` is commented out. Consequently, setting `Seed:Enabled=true` alone does not run the seeder.

For a controlled local bootstrap:

1. ensure the database migration has completed;
2. use a strong temporary development password that satisfies the Identity policy;
3. enable the initializer call only for the bootstrap run;
4. run with `ASPNETCORE_ENVIRONMENT=Development` and `Seed:Enabled=true`;
5. stop the API after successful seeding;
6. disable automatic seeding/initialization again;
7. start normally and test each account;
8. never use these accounts or passwords outside a local demonstration.

The seeder is idempotent for its known records, but it does not reset passwords for users that already exist. If a configured seed password changes later, existing users retain their original password.

### 6.3 Production bootstrap requirement

Before production, implement and approve one of these mechanisms:

- a one-time deployment command that creates the first System Admin and Government Reviewer and then disables itself;
- an enterprise identity-provider integration with an audited role-assignment workflow;
- an offline administration utility executed by two authorized operators.

The bootstrap must:

- hash passwords through ASP.NET Core Identity rather than inserting password data directly;
- record the approving operators and timestamp;
- require immediate credential rotation where temporary credentials are used;
- prevent re-execution after successful completion;
- avoid printing credentials or tokens in logs;
- create an audit trail retained according to policy.

## 7. Import the operational Postman workspace

Import:

- `postman/MedSync API Collections.postman_collection.json`;
- `postman/medsync.postman_environment.json`.

Select the **medsync** environment and set the needed local secrets. A successful login automatically saves the access token to `BEARER_TOKEN`; subsequent protected requests inherit it.

See the [Postman collection guide](postman-collection.md) for automatic workflow variables, role switching and endpoint-specific instructions.

## 8. System Admin setup

### 8.1 Validate the System Admin

1. login as the bootstrap System Admin;
2. call `GET /api/v1/auth/me`;
3. verify the `SystemAdmin` role and that no unintended hospital context is present;
4. retain the request correlation ID as setup evidence.

### 8.2 Create organizations

Use `POST /api/v1/organizations` to create:

- the government agency organization;
- each hospital organization and its initial hospital;
- insurer or supplier organizations when their reference identities are needed.

For a hospital organization, supply `hospitalName`, `stateCode` and `facilityLevel`. Organization and hospital codes must be unique and should remain stable after onboarding.

Current first-slice limitation: hospital creation returns the `Organization` response but not the newly created `Hospital.Id`, and there is no public hospital-list/detail endpoint. The `HospitalId` is required for staff invitation. Until the API is enhanced, an authorized technical operator must retrieve it through an approved administrative database query or use the seeded hospital. Do not expose unrestricted database access to ordinary administrators.

### 8.3 Establish the first Hospital Admin

Once the hospital ID is known, call:

```text
POST /api/v1/hospitals/{hospitalId}/staff/invitations
```

Assign only `HospitalAdmin`, provide a temporary password and communicate it through an approved secure channel. Verify that the returned profile contains the intended `OrganizationId`, `HospitalId` and role.

## 9. Government setup

### 9.1 Establish Government Reviewers

The public staff invitation API intentionally permits hospital staff roles only and cannot onboard a Government Reviewer. Use the approved privileged bootstrap/identity process to associate reviewers with the government organization.

For each reviewer:

1. verify identity and employment authority;
2. create a unique account; never share reviewer credentials;
3. assign only the required government membership;
4. test login and `GET /api/v1/auth/me`;
5. confirm that identifiable patient evidence remains hidden without a case-specific access grant.

### 9.2 Load the national catalogue

Government Reviewer or System Admin uses `POST /api/v1/catalogue/items` for each approved medicine or medical supply.

Validate:

- unique national code;
- normalized product name;
- medicine/supply category;
- billable unit;
- generic name, strength and form where applicable.

Use `GET /api/v1/catalogue/items` to confirm searchability before publishing prices or allowing prescription.

### 9.3 Draft and publish price bands

For every item/context that hospitals will bill:

1. create a draft with `POST /api/v1/government/price-bands`;
2. review minimum, reference and maximum minor-unit amounts;
3. review currency, geography, facility level, payer and effective dates;
4. publish with `POST /api/v1/government/price-bands/{id}/publish`;
5. test using `POST /api/v1/pricing/resolve` for representative hospitals and payer types.

Publishing rejects overlapping, equally specific bands. More specific valid bands take precedence during resolution. Published versions are immutable except for prospective expiry.

Before hospital go-live, test at least:

- one normal item for every facility level;
- each supported state and local-government-area override;
- self-pay and each supported payer category;
- effective-date boundaries;
- missing-price behavior;
- the exact maximum used by the above-ceiling rule.

## 10. Hospital Admin setup

### 10.1 Invite operational staff

Invite staff through:

```text
POST /api/v1/hospitals/{hospitalId}/staff/invitations
```

Supported invitation roles are:

- `Doctor`;
- `Laboratory`;
- `Cashier`;
- `Pharmacy`;
- `HospitalAdmin`.

Use a unique named account for every person. Apply least privilege and avoid combining Doctor, Cashier and Pharmacy unless there is a documented need; even when roles are combined, encounter-level separation rules still apply.

### 10.2 Credential activation checklist

For each invited user:

1. deliver the temporary password separately from the username;
2. require the user to login and confirm their profile;
3. require a password change before real use;
4. verify organization, hospital and roles;
5. test one permitted action and one action that must return `403`;
6. record onboarding approval outside the application if required by policy.

Password policy requires at least 10 characters, uppercase, lowercase, a digit and a non-alphanumeric character. Five failed attempts trigger lockout behavior.

### 10.3 Current account-lifecycle limitation

The first slice supports staff invitation but does not yet expose staff listing, role modification, suspension or removal endpoints. Production go-live requires a controlled account-lifecycle procedure and should add these APIs before broad onboarding. Never delete clinical, financial, oversight or audit data when a staff member leaves.

## 11. Pharmacy and inventory setup

Every item that may be dispensed needs at least one hospital-owned inventory batch with:

- catalogue item ID;
- hospital and organization IDs;
- batch number;
- expiry date;
- quantity on hand.

Current first-slice limitation: there is no public stock-receipt or inventory-batch creation endpoint. The development seeder creates demonstration batches, but production inventory initialization requires a controlled import/migration process until supplier/procurement and stock-receipt APIs are implemented.

The import process should validate:

- the catalogue item exists and is active;
- `(HospitalId, CatalogueItemId, BatchNumber)` is unique;
- quantities are non-negative;
- expiry dates are valid;
- source/supplier evidence is retained;
- a stock transaction or equivalent opening-balance audit record is created;
- totals reconcile to the hospital's approved opening stock count.

After import, login as Pharmacy and call `GET /api/v1/pharmacy/inventory`. Confirm correct item, batch, expiry and quantity before permitting live dispensing.

## 12. Actor readiness validation

### 12.1 Doctor

1. login and verify Doctor/hospital context;
2. search the national catalogue;
3. create a hospital patient;
4. start an encounter;
5. add a diagnosis;
6. create a test order;
7. submit a prescription;
8. complete the encounter;
9. confirm the doctor cannot invoice their own encounter.

### 12.2 Laboratory

1. login and verify Laboratory/hospital context;
2. record a result for an `Ordered` test;
3. confirm a second result is rejected;
4. confirm the laboratory account cannot create invoices or dispense.

### 12.3 Cashier

1. login separately from the doctor;
2. invoice every prescription line exactly once;
3. confirm the resolved price-band snapshot;
4. test a price within the approved range;
5. test that an above-ceiling line blocks collection;
6. correct the line or request a government exception;
7. record payment only after price approval;
8. later settle a generated refund with a traceable reference.

### 12.4 Pharmacy

1. login separately from doctor and cashier;
2. confirm the paid/authorized invoice appears in the dispensing queue;
3. choose a matching, non-expired batch with sufficient stock;
4. dispense no more than the invoice quantity;
5. confirm stock decreases without becoming negative;
6. run a partial-finalization test and confirm credit note/refund creation.

### 12.5 Patient

1. self-register through `POST /api/v1/auth/patients/register` or login to an existing portal account;
2. verify `GET /api/v1/auth/me` returns `Patient`;
3. confirm only the patient's own invoices and refunds are visible;
4. submit a complaint against the patient's own invoice;
5. confirm another patient's invoice cannot be accessed.

A doctor-created clinical patient does not automatically receive portal credentials. Patient self-registration creates an Identity-linked patient. A production patient-linking/identity-verification workflow is needed when an existing clinical record must be activated for portal use.

### 12.6 Hospital Admin and Government Reviewer

1. verify review lists are restricted to permitted scope;
2. inspect rule and AI evidence;
3. confirm a government reviewer sees pseudonymous patient evidence by default;
4. create an authorized, time-limited patient-access grant through the Hospital Admin;
5. verify access expiry and audit history;
6. resolve a review with a human outcome and explanation;
7. confirm AI risk is treated as evidence rather than an automatic verdict.

## 13. AI scoring setup

### 13.1 Simulator-first validation

Begin with:

```text
RiskScoring:Mode=Simulator
```

The deterministic simulator uses the same application contract as the external service and lets the team validate outbox delivery, idempotency, review creation and UI behavior without model/network dependency.

Create a prescription and invoice, then verify:

- the clinical/financial API succeeds without waiting for scoring;
- an `OutboxMessage` is created;
- the hosted worker processes or retries the message;
- a `RiskAssessment` records model name, version, score, reasons and correlation ID;
- a qualifying score creates a review case;
- failures do not roll back treatment, invoicing, payment or dispensing.

### 13.2 External FastAPI scorer

Before switching to `Http` mode:

1. deploy the scorer over an authenticated, encrypted network path;
2. implement `POST /v1/risk-scores` exactly as documented;
3. verify pseudonymization and prohibit unnecessary patient identifiers;
4. support correlation and idempotency IDs;
5. set strict timeouts and safe retry behavior;
6. publish model name/version and reason codes;
7. test downtime and malformed responses;
8. monitor latency, error rate, score distribution and review yield;
9. establish model rollback and approval procedures.

See the [AI scoring service guide](ai-scoring.md) for the complete contract and model lifecycle.

## 14. Go-live smoke test

Run this journey in staging using synthetic data:

1. readiness succeeds;
2. every actor can login and `GET /auth/me` shows the correct tenant and role;
3. catalogue search and price resolution succeed;
4. Doctor creates patient → encounter → diagnosis/test → prescription;
5. Laboratory records the test result;
6. Cashier creates an in-range invoice and records payment;
7. Pharmacy dispenses part of the invoice and finalizes;
8. credit note and exact refund obligation are created;
9. Cashier settles the refund;
10. a patient complaint and fraud-review case can be investigated;
11. government evidence remains pseudonymous without a grant;
12. audit events and correlation IDs reconstruct the journey;
13. AI downtime does not block the clinical/financial transaction;
14. an outbox retry eventually produces one idempotent assessment;
15. a user from a second hospital cannot access the first hospital's records.

Do not approve go-live based only on successful HTTP responses. Reconcile invoice totals, payment values, dispensed quantities, stock balances, credit notes, refunds and audit events.

## 15. Production readiness checklist

### Infrastructure and security

- [ ] PostgreSQL uses protected credentials, encryption, backups and tested restore procedures.
- [ ] JWT signing keys are environment-specific, securely stored and rotated.
- [ ] HTTPS is enforced at the trusted ingress/reverse proxy.
- [ ] CORS contains only approved frontend origins.
- [ ] Forwarded-header trust is restricted to known proxies.
- [ ] Logs do not expose credentials, raw tokens or unnecessary patient data.
- [ ] Monitoring covers API readiness, database health, errors, latency and outbox backlog.
- [ ] Package vulnerability and test checks pass.

### Identity and tenancy

- [ ] Production bootstrap process is approved and disabled after use.
- [ ] Every user has a unique named account and least-privilege role.
- [ ] Hospital and organization IDs have been independently verified.
- [ ] Staff removal/suspension process exists.
- [ ] Cross-hospital isolation tests pass.
- [ ] Refresh-token reuse and account lockout have been tested.

### Government and hospital data

- [ ] National catalogue has been validated by its owner.
- [ ] Required price bands are published for every live billing context.
- [ ] Price-resolution boundary tests pass.
- [ ] Opening inventory is approved and reconciled.
- [ ] Expired or zero-stock batches cannot be dispensed.
- [ ] Above-ceiling payment blocking and government decisions work.

### Privacy, fraud and audit

- [ ] Government evidence is pseudonymous by default.
- [ ] Patient-access grants are justified, time-limited and audited.
- [ ] AI is non-blocking and never produces an automatic fraud verdict.
- [ ] Human review outcomes and notes are retained.
- [ ] Audit and record-retention policies are approved.
- [ ] Incident reporting and patient complaint escalation owners are known.

## 16. Recurring operational schedule

| Frequency | Owner | Activity |
| --- | --- | --- |
| Continuous | Technical operator | Monitor readiness, errors, database capacity, outbox backlog and scoring failures. |
| Daily | Pharmacy | Reconcile stock movements, expiring batches, dispensing and negative-stock alerts. |
| Daily | Cashier/finance | Reconcile invoices, payments, credit notes, pending refunds and settlement references. |
| Daily | Hospital reviewer | Triage high-risk rule/AI review cases and urgent complaints. |
| Weekly | Hospital Admin | Review staff access, unresolved complaints, refunds and separation-of-duties exceptions. |
| Weekly | Government Reviewer | Review exception requests, anomalous pricing and published-band coverage. |
| Monthly | Government/data governance | Review catalogue quality, pricing coverage and version changes. |
| Monthly | Security/operations | Review privileged access, audit anomalies, backups and restore evidence. |
| Per model release | AI/model-risk owner | Validate performance, explanations, bias, drift, thresholds and rollback. |

## 17. First-slice operational gaps

The following capabilities are not yet complete public workflows and should be resolved or governed before production scale:

- production-grade initial System Admin and Government Reviewer bootstrap;
- hospital listing/detail response needed to retrieve a newly created `HospitalId`;
- staff listing, activation, suspension, role change and removal;
- initial inventory/stock receipt and supplier procurement APIs;
- insurer organization membership and full claims processing;
- patient identity verification and linking an existing clinical patient to a portal account;
- live payment-gateway settlement and reconciliation;
- bulk government catalogue/price import and approval workflow;
- public hospital ranking and hospital-board reporting.

These gaps do not invalidate the demonstrable first slice, but they must not be hidden behind manual database edits in a production operating model. Any temporary administrative data operation must be authorized, validated, audited and replaced by a supported workflow.

## 18. Related documentation

- [Platform overview](platform-overview.md)
- [Backend architecture](backend.md)
- [Entities, tables and relationships](entities-and-relationships.md)
- [Postman collection guide](postman-collection.md)
- [Integration guide](integration-guide.md)
- [AI scoring service](ai-scoring.md)
