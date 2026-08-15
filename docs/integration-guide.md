# MedSync integration guide

## 1. Intended audience

This guide is for engineers integrating the React frontend, mobile clients, hospital systems, payment reconciliation tools or the FastAPI scoring service with MedSync.

For internal implementation details, read [Backend architecture](backend.md). For the scoring contract, read [AI scoring service](ai-scoring.md).

## 2. Start the API locally

Prerequisites:

- .NET SDK 10;
- Docker with Compose;
- ports 5194 and 5432 available.

Start PostgreSQL and the API:

```bash
docker compose up -d postgres
dotnet tool restore
dotnet run --project src/Api
```

Useful URLs:

| URL | Description |
| --- | --- |
| `http://localhost:5194/swagger` | Interactive OpenAPI documentation. |
| `http://localhost:5194/health/live` | API process liveness. |
| `http://localhost:5194/health/ready` | API and PostgreSQL readiness. |

The local base URL in the examples is:

```text
http://localhost:5194/api/v1
```

## 3. Development identities

When `Seed:Enabled` is true, the following development accounts are created. Their shared local-only password is `MedSync-Dev-2026!`.

| Email | Role |
| --- | --- |
| `admin@medsync.local` | System administrator |
| `government@medsync.local` | Government reviewer |
| `doctor@medsync.local` | Doctor |
| `cashier@medsync.local` | Cashier |
| `pharmacy@medsync.local` | Pharmacy |
| `lab@medsync.local` | Laboratory |
| `hospitaladmin@medsync.local` | Hospital administrator |

These accounts and password must never be enabled in a shared or production environment.

## 4. HTTP conventions

### 4.1 Content and naming

- Requests and responses use `application/json`.
- JSON property names are camel case.
- UUIDs are represented as strings.
- Enumerations are represented by their names, for example `"Cash"` and `"PriceReviewRequired"`.
- UTC instants use ISO 8601, for example `"2026-08-15T10:42:11.417Z"`.
- Calendar dates use `YYYY-MM-DD`.
- Empty optional values use JSON `null` or may be omitted when the client serializer supports that.

### 4.2 Money

All monetary values use integer minor units with a separate ISO currency code. Do not send decimal currency values.

Examples for NGN:

| Display value | API value |
| --- | --- |
| NGN 120.00 | `12000` |
| NGN 1,200.00 | `120000` |
| NGN 24,600.00 | `2460000` |

TypeScript display helper:

```ts
export function formatMoney(amountMinor: number, currency = "NGN") {
  return new Intl.NumberFormat("en-NG", {
    style: "currency",
    currency,
  }).format(amountMinor / 100);
}
```

Use an integer-safe type. JavaScript's safe integer range is sufficient for ordinary hospital invoices, but large analytical totals may need `bigint` or string transport in a future reporting API.

### 4.3 Pagination

List endpoints accept:

- `page`, minimum 1;
- `pageSize`, clamped to 1–100.

Response shape:

```json
{
  "items": [],
  "page": 1,
  "pageSize": 25,
  "total": 0
}
```

### 4.4 Correlation IDs

Clients may send:

```http
X-Correlation-ID: checkout-6f2cc39a
```

The API returns the selected/generated ID in the same response header and in error responses. Use a new ID for each user operation and include it in support logs. Do not place patient names or other sensitive data in a correlation ID.

## 5. Authentication

### 5.1 Patient registration

```bash
curl -X POST http://localhost:5194/api/v1/auth/patients/register \
  -H 'Content-Type: application/json' \
  -d '{
    "email": "amina@example.com",
    "password": "Amina-Test-2026!",
    "firstName": "Amina",
    "lastName": "Yusuf",
    "dateOfBirth": "1992-05-12",
    "sex": "Female",
    "phoneNumber": "+2348000000000"
  }'
```

Registration creates both the Identity account and platform patient record, then returns tokens.

### 5.2 Login

```bash
curl -X POST http://localhost:5194/api/v1/auth/login \
  -H 'Content-Type: application/json' \
  -d '{
    "email": "doctor@medsync.local",
    "password": "MedSync-Dev-2026!"
  }'
```

Response:

```json
{
  "accessToken": "eyJ...",
  "refreshToken": "...",
  "accessTokenExpiresAtUtc": "2026-08-15T11:15:00Z",
  "user": {
    "id": "a428a209-f3e5-4a5b-9098-d96f60ab3cca",
    "email": "doctor@medsync.local",
    "displayName": "Ada Doctor",
    "organizationId": "bb4e652b-1617-435c-9b7a-a364f1b8f444",
    "hospitalId": "10f81288-a5a0-4e62-af63-dd0bcfae36ae",
    "roles": ["Doctor"]
  }
}
```

If an account belongs to multiple organizations, include `organizationId` in the login request. Tokens always represent one active tenant context.

### 5.3 Authenticated requests

```bash
curl http://localhost:5194/api/v1/auth/me \
  -H "Authorization: Bearer $ACCESS_TOKEN"
```

### 5.4 Refresh

```bash
curl -X POST http://localhost:5194/api/v1/auth/refresh \
  -H 'Content-Type: application/json' \
  -d '{ "refreshToken": "CURRENT_REFRESH_TOKEN" }'
```

Replace both tokens with the returned pair. A refresh token is single-use. Reusing it revokes the complete token family.

### 5.5 Logout and password change

```bash
curl -X POST http://localhost:5194/api/v1/auth/logout \
  -H 'Content-Type: application/json' \
  -d '{ "refreshToken": "CURRENT_REFRESH_TOKEN" }'
```

```bash
curl -X PUT http://localhost:5194/api/v1/auth/password \
  -H "Authorization: Bearer $ACCESS_TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{
    "currentPassword": "MedSync-Dev-2026!",
    "newPassword": "A-New-Password-2026!"
  }'
```

Changing a password revokes all active refresh tokens for the user.

### 5.6 Browser token guidance

The current API returns both tokens in JSON. A browser client should:

- keep the access token in memory where practical;
- avoid localStorage for long-lived refresh tokens;
- protect any persisted token against XSS and device sharing;
- serialize refresh requests so one expired access token does not cause several concurrent rotations;
- clear the complete session on `refresh_reuse` or failed refresh.

For production browser deployment, consider enhancing the API to place the refresh token in a `Secure`, `HttpOnly`, `SameSite` cookie and add CSRF controls.

## 6. Error handling

Errors use RFC 7807 Problem Details:

```json
{
  "type": "https://medsync.example/problems/price_review_required",
  "title": "The request could not be completed.",
  "status": 422,
  "detail": "Payment is blocked until every above-ceiling price is corrected or approved by government.",
  "code": "price_review_required",
  "correlationId": "checkout-6f2cc39a"
}
```

Client behaviour by status:

| Status | Client action |
| --- | --- |
| 400 | Show validation feedback; do not automatically retry. |
| 401 | Attempt one serialized refresh; otherwise return to login. |
| 403 | Hide/disable the action and show an authorization message. |
| 404 | Treat the resource as unavailable in the current tenant. |
| 409 | Reload current state; retry only after reconciling the conflict. |
| 422 | Show the business-policy reason and direct the user to its corrective workflow. |
| 429 | Respect rate limits and retry with backoff. |
| 500 | Show a generic error and retain the correlation ID for support. |

Do not branch only on the human-readable `detail`. Use the stable `code` field.

## 7. Endpoint catalogue

### 7.1 Authentication

| Method and route | Authorization | Purpose |
| --- | --- | --- |
| `POST /api/v1/auth/patients/register` | Anonymous | Create patient account and platform patient record. |
| `POST /api/v1/auth/login` | Anonymous | Authenticate and select tenant membership. |
| `POST /api/v1/auth/refresh` | Anonymous | Rotate refresh token and issue new pair. |
| `POST /api/v1/auth/logout` | Anonymous with token body | Revoke a refresh token. |
| `PUT /api/v1/auth/password` | Authenticated | Change password and revoke refresh tokens. |
| `GET /api/v1/auth/me` | Authenticated | Get active user, tenant and role context. |

Authentication endpoints are rate-limited to ten requests per minute per remote IP for registration, login and refresh.

### 7.2 Administration

| Method and route | Role | Purpose |
| --- | --- | --- |
| `POST /api/v1/organizations` | `SystemAdmin` | Create an organization and optional hospital. |
| `POST /api/v1/hospitals/{hospitalId}/staff/invitations` | `HospitalAdmin`, `SystemAdmin` | Create staff identity and membership. |

An invitation currently creates the user with a supplied temporary password; delivery and forced first-login password change are future enhancements.

### 7.3 Catalogue and pricing

| Method and route | Role | Purpose |
| --- | --- | --- |
| `GET /api/v1/catalogue/items?search=&page=&pageSize=` | Authenticated | Search active catalogue items. |
| `POST /api/v1/catalogue/items` | `GovernmentReviewer`, `SystemAdmin` | Add a national item. |
| `POST /api/v1/government/price-bands` | `GovernmentReviewer` | Create a draft price band. |
| `POST /api/v1/government/price-bands/{id}/publish` | `GovernmentReviewer` | Publish a non-conflicting band. |
| `POST /api/v1/government/price-bands/{id}/expire` | `GovernmentReviewer` | Prospectively expire a published band. |
| `POST /api/v1/pricing/resolve` | Authenticated | Resolve the applicable band for item/hospital/payer/time. |

### 7.4 Clinical

| Method and route | Role | Purpose |
| --- | --- | --- |
| `POST /api/v1/patients` | `Doctor`, `HospitalAdmin` | Register a patient at the active hospital. |
| `POST /api/v1/encounters` | `Doctor` | Start an encounter for a hospital patient. |
| `POST /api/v1/encounters/{encounterId}/diagnoses` | `Doctor` | Record a diagnosis as attending doctor. |
| `POST /api/v1/encounters/{encounterId}/test-orders` | `Doctor` | Order a diagnostic test. |
| `POST /api/v1/test-orders/{testOrderId}/results` | `Laboratory`, `Doctor` | Record the one result for an ordered test. |
| `POST /api/v1/encounters/{encounterId}/prescriptions` | `Doctor` | Submit unique positive-quantity prescription lines. |
| `POST /api/v1/encounters/{encounterId}/complete` | `Doctor` | Complete an encounter after at least one diagnosis. |

### 7.5 Billing and price exceptions

| Method and route | Role | Purpose |
| --- | --- | --- |
| `POST /api/v1/prescriptions/{prescriptionId}/invoices` | `Cashier` | Invoice every prescription line and snapshot price bands. |
| `GET /api/v1/invoices/{invoiceId}` | Authenticated | Get an invoice; patients are restricted to their own. |
| `PUT /api/v1/invoice-lines/{invoiceLineId}/price` | `Cashier` | Correct an unpaid line at/below the ceiling. |
| `POST /api/v1/invoice-lines/{invoiceLineId}/price-exception-requests` | `Cashier` | Request government approval above the ceiling. |
| `POST /api/v1/government/price-exception-requests/{requestId}/decision` | `GovernmentReviewer` | Approve/reject an exception. |
| `POST /api/v1/invoices/{invoiceId}/payments` | `Cashier` | Record cash, transfer, POS/card or insurer authorization. |

### 7.6 Pharmacy and refunds

| Method and route | Role | Purpose |
| --- | --- | --- |
| `GET /api/v1/pharmacy/dispensing-queue` | `Pharmacy` | List fully authorized, not-completed invoices. |
| `GET /api/v1/pharmacy/inventory?catalogueItemId=&page=&pageSize=` | `Pharmacy` | List batches ordered by expiry. |
| `POST /api/v1/invoices/{invoiceId}/dispenses` | `Pharmacy` | Record batch-level issue and optionally finalize. |
| `POST /api/v1/refunds/{refundId}/settle` | `Cashier` | Settle a pending refund with external reference. |

### 7.7 Patient portal and oversight

| Method and route | Role | Purpose |
| --- | --- | --- |
| `GET /api/v1/me/care-activity` | `Patient` | Return recent encounters and pending refund total. |
| `GET /api/v1/me/invoices` | `Patient` | Return the patient's invoices. |
| `GET /api/v1/me/refunds` | `Patient` | Return the patient's refunds. |
| `POST /api/v1/complaints` | `Patient` | Submit a complaint, optionally linked to own invoice. |
| `GET /api/v1/reviews` | `HospitalAdmin`, `GovernmentReviewer` | List permitted review cases. |
| `GET /api/v1/reviews/{reviewId}/evidence` | `HospitalAdmin`, `GovernmentReviewer` | Return rule/model evidence and privacy-controlled patient data. |
| `POST /api/v1/reviews/{reviewId}/patient-access` | `HospitalAdmin` | Grant named reviewer access for 1–168 hours. |
| `POST /api/v1/reviews/{reviewId}/resolve` | `HospitalAdmin`, `GovernmentReviewer` | Record human outcome and note. |
| `GET /api/v1/audit-events` | `HospitalAdmin`, `GovernmentReviewer`, `SystemAdmin` | Query permitted audit activity. |

## 8. Core payload examples

### 8.1 Create patient and encounter

```json
POST /api/v1/patients

{
  "firstName": "David",
  "lastName": "Okoro",
  "dateOfBirth": "1985-01-01",
  "sex": "Male",
  "phoneNumber": "+2348000000011",
  "email": null
}
```

```json
POST /api/v1/encounters

{
  "patientId": "PATIENT_UUID",
  "reason": "Fever and weakness",
  "priority": "Urgent"
}
```

### 8.2 Diagnosis, test and prescription

```json
POST /api/v1/encounters/ENCOUNTER_UUID/diagnoses

{
  "code": "R50.9",
  "description": "Fever, unspecified",
  "isPrimary": true
}
```

```json
POST /api/v1/encounters/ENCOUNTER_UUID/test-orders

{
  "testCode": "FBC",
  "testName": "Full blood count",
  "clinicalNote": "Persistent fever"
}
```

```json
POST /api/v1/test-orders/TEST_ORDER_UUID/results

{
  "resultText": "White blood cell count within reference range.",
  "structuredJson": "{\"wbc\":{\"value\":6.8,\"unit\":\"10^9/L\"}}",
  "isAbnormal": false
}
```

```json
POST /api/v1/encounters/ENCOUNTER_UUID/prescriptions

{
  "items": [
    {
      "catalogueItemId": "CATALOGUE_ITEM_UUID",
      "quantity": 20,
      "directions": "Take one capsule twice daily after meals"
    }
  ]
}
```

### 8.3 Resolve price and create invoice

```json
POST /api/v1/pricing/resolve

{
  "catalogueItemId": "CATALOGUE_ITEM_UUID",
  "hospitalId": "HOSPITAL_UUID",
  "payerType": null,
  "atUtc": "2026-08-15T10:00:00Z"
}
```

```json
{
  "priceBandId": "PRICE_BAND_UUID",
  "version": 1,
  "minimumAmountMinor": 12000,
  "referenceAmountMinor": 15000,
  "maximumAmountMinor": 18000,
  "currency": "NGN"
}
```

Use each returned prescription-line ID:

```json
POST /api/v1/prescriptions/PRESCRIPTION_UUID/invoices

{
  "items": [
    {
      "prescriptionLineId": "PRESCRIPTION_LINE_UUID",
      "unitAmountMinor": 15000,
      "payerType": null
    }
  ]
}
```

Do not calculate the applicable band exclusively in the frontend. The backend always resolves and snapshots the authoritative version during invoice creation.

### 8.4 Correct or request exception

```json
PUT /api/v1/invoice-lines/INVOICE_LINE_UUID/price

{
  "unitAmountMinor": 18000
}
```

```json
POST /api/v1/invoice-lines/INVOICE_LINE_UUID/price-exception-requests

{
  "reason": "Documented emergency procurement cost; supporting evidence retained by hospital."
}
```

```json
POST /api/v1/government/price-exception-requests/REQUEST_UUID/decision

{
  "approve": true,
  "decisionNote": "Approved for this invoice after evidence review."
}
```

### 8.5 Payment

```json
POST /api/v1/invoices/INVOICE_UUID/payments

{
  "method": "PosCard",
  "amountMinor": 300000,
  "currency": "NGN",
  "externalReference": "POS-20260815-420031"
}
```

Allowed methods are `Cash`, `Transfer`, `PosCard` and `InsurerAuthorization`. The external reference must be unique within the hospital.

### 8.6 Dispensing

First query inventory by catalogue item, then submit the selected batch:

```json
POST /api/v1/invoices/INVOICE_UUID/dispenses

{
  "items": [
    {
      "invoiceLineId": "INVOICE_LINE_UUID",
      "inventoryBatchId": "INVENTORY_BATCH_UUID",
      "quantityDispensed": 18
    }
  ],
  "finalize": true
}
```

`finalize: false` saves a partial issue and permits another pharmacy operation. `finalize: true` closes dispensing and creates a refund for every remaining paid unit.

### 8.7 Complaint and review

```json
POST /api/v1/complaints

{
  "hospitalId": "HOSPITAL_UUID",
  "invoiceId": "INVOICE_UUID",
  "subject": "Item paid for but not received",
  "description": "One IV set listed on my invoice was not issued."
}
```

```json
POST /api/v1/reviews/REVIEW_UUID/patient-access

{
  "reviewerUserId": "GOVERNMENT_REVIEWER_UUID",
  "reason": "Patient identity is required to verify the documented complaint.",
  "hours": 24
}
```

```json
POST /api/v1/reviews/REVIEW_UUID/resolve

{
  "outcome": "ConfirmedFraud",
  "note": "Billing, dispensing and interview evidence reviewed."
}
```

Never display a model score as a confirmed outcome before this human-review step.

## 9. End-to-end integration order

```mermaid
sequenceDiagram
    participant DoctorUI as "Doctor UI"
    participant CashierUI as "Cashier UI"
    participant PharmacyUI as "Pharmacy UI"
    participant PatientUI as "Patient UI"
    participant API as "MedSync API"

    DoctorUI->>API: "Create patient / encounter"
    DoctorUI->>API: "Diagnosis, tests and prescription"
    CashierUI->>API: "Create invoice from prescription lines"
    API-->>CashierUI: "Price snapshots and invoice status"
    alt "PriceReviewRequired"
        CashierUI->>API: "Correct price or request exception"
    end
    CashierUI->>API: "Record full payment or authorization"
    PharmacyUI->>API: "Load queue and inventory"
    PharmacyUI->>API: "Record/finalize actual dispensing"
    API-->>PatientUI: "Invoice, care activity and pending refund"
    PatientUI->>API: "Optional complaint"
```

The frontend should use server state as authoritative after every command. Do not infer a final invoice, dispense or refund status only from the submitted request.

## 10. TypeScript client pattern

```ts
type ProblemDetails = {
  type: string;
  title: string;
  status: number;
  detail?: string;
  code: string;
  correlationId: string;
};

export class MedSyncApiError extends Error {
  constructor(public problem: ProblemDetails) {
    super(problem.detail ?? problem.title);
  }
}

export async function medSyncRequest<T>(
  path: string,
  accessToken: string,
  init: RequestInit = {},
): Promise<T> {
  const response = await fetch(`http://localhost:5194/api/v1${path}`, {
    ...init,
    headers: {
      Accept: "application/json",
      "Content-Type": "application/json",
      "X-Correlation-ID": crypto.randomUUID(),
      Authorization: `Bearer ${accessToken}`,
      ...init.headers,
    },
  });

  if (!response.ok) {
    const problem = (await response.json()) as ProblemDetails;
    throw new MedSyncApiError(problem);
  }

  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}
```

Add one centralized refresh coordinator around this function. Retry an original request at most once after a successful refresh.

## 11. Frontend screen mapping

| Frontend workspace | Primary endpoints |
| --- | --- |
| Doctor | Patients, encounters, diagnoses, test orders/results, prescriptions and encounter completion. |
| Cashier | Prescription invoicing, invoice price correction, exception requests, payments and refund settlement. |
| Pharmacy | Dispensing queue, inventory and dispensing commands. |
| Patient | Authentication, care activity, invoices, refunds and complaints. |
| Hospital administrator | Staff invitations, review queue/evidence, patient-access grants and audit events. |
| System administrator | Organization onboarding and audit events. |
| Government | Catalogue creation, price-band lifecycle, price-exception decisions, review evidence/outcomes and audit events. |

Dashboard metrics in the current React prototype are static. Integrate resource endpoints first, then add purpose-built aggregate dashboard queries instead of calculating national/hospital metrics in the browser.

## 12. External-system integration guidance

### 12.1 Hospital information systems

- Store the MedSync patient UUID and hospital MRN mapping.
- Use an integration-specific identity rather than a shared human account when service accounts are added.
- Preserve source-system references in future extension fields instead of overloading correlation IDs.
- Make create operations idempotent before enabling automatic retries from another system.

The current public API does not yet expose formal service-account credentials or general idempotency keys for business commands. Coordinate those additions before unattended production integration.

### 12.2 Payments

The API records/reconciles payments; it does not call a live gateway. A future payment adapter should:

- verify signed gateway webhooks;
- map the gateway transaction to `externalReference`;
- process webhooks idempotently;
- avoid trusting a browser-only “payment successful” signal;
- reconcile settlement and refund status asynchronously.

### 12.3 Insurer authorization

`InsurerAuthorization` is currently a payment method representing external authorization. Full claim submission, decision, remittance and reversal APIs are not implemented.

### 12.4 AI scorer

The risk scorer is not called by frontend clients. The .NET outbox worker owns that interaction. See [AI scoring service](ai-scoring.md) for the exact contract.

## 13. CORS and environments

The default allowed browser origin is `http://localhost:5173`. Configure deployed origins explicitly:

```bash
export Cors__AllowedOrigins__0=https://app.medsync.example
export Cors__AllowedOrigins__1=https://government.medsync.example
```

Do not use wildcard origins with bearer credentials. Keep separate configuration and secrets for development, test, staging and production.

## 14. Integration testing

Run all tests:

```bash
dotnet test MedSync.slnx
```

The PostgreSQL journey test uses Testcontainers and requires Docker. It covers:

- patient registration;
- refresh-token rotation and reuse detection;
- seeded staff authentication;
- patient, encounter and prescription creation;
- authoritative price resolution;
- above-ceiling invoice status;
- blocked payment before correction/approval.

Use Swagger or an API client to exercise the remaining role journeys with the seeded identities.

## 15. Production integration checklist

- Replace the JWT placeholder with a managed secret of at least 32 bytes.
- Disable development seeding.
- Restrict CORS to deployed frontend origins.
- Terminate TLS at a trusted reverse proxy and configure forwarded-header trust.
- Use a managed PostgreSQL service with encrypted backups and tested recovery.
- Establish token storage and logout policy for every client type.
- Add MFA/federation for privileged users.
- Add service authentication before external hospital or AI integrations.
- Define request idempotency for automated write clients.
- Alert on readiness, audit access, outbox backlog, high retry counts and refund age.
- Complete privacy, retention, consent and regulatory review for the deployment jurisdiction.
- Execute the Testcontainers journey and security tests in CI.

## 16. Related documentation

- [Platform overview](platform-overview.md)
- [Backend architecture](backend.md)
- [AI scoring service](ai-scoring.md)
