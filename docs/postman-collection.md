# MedSync Postman collection guide

## 1. Files

The repository contains two import-ready Postman files:

| File | Purpose |
| --- | --- |
| `postman/MedSync API Collections.postman_collection.json` | Requests, sample bodies, inherited bearer authentication, response tests and workflow-variable capture. |
| `postman/medsync.postman_environment.json` | Local base URL, credentials, access/refresh tokens and captured workflow identifiers. |

The collection is named **MedSync API Collections** and the environment is named **medsync**.

## 2. Import and first use

1. Start MedSync and confirm `http://localhost:5194/health/ready` succeeds.
2. In Postman, select **Import** and import both JSON files from the `postman` directory.
3. Select **medsync** from Postman's environment selector in the upper-right corner.
4. Open the environment and supply only the secrets needed for the test:
   - `DEV_PASSWORD` for the seeded staff-role logins;
   - `PATIENT_PASSWORD` for patient registration;
   - or `LOGIN_EMAIL` and `LOGIN_PASSWORD` for a generic login.
5. Send a login request under `01 - Authentication`.
6. Send `Current User` to verify the active user, hospital and roles.

`BASE_URL` defaults to `http://localhost:5194`. Change it when testing another deployment. Do not append `/api/v1`; every request already includes its complete route.

Passwords and tokens are intentionally blank in the committed environment. Never commit a populated exported environment. Prefer Postman's local/current secret values or a team-approved secret manager.

## 3. Automatic bearer-token handling

The collection defines bearer authentication once at collection level:

```text
Authorization: Bearer {{BEARER_TOKEN}}
```

The following requests automatically parse a successful response and update the active **medsync** environment:

- `Register Patient`;
- `Login - Current Credentials`;
- every request under `Development Role Logins`;
- `Refresh Session`.

They save:

- `BEARER_TOKEN`;
- `REFRESH_TOKEN`;
- `ACCESS_TOKEN_EXPIRES_AT_UTC`;
- `USER_ID`;
- `ORGANIZATION_ID` and `HOSPITAL_ID` when returned by the selected membership.

All protected requests inherit `BEARER_TOKEN`; no token needs to be pasted into individual requests. `Refresh Session` replaces both tokens because MedSync refresh tokens rotate and are single-use. `Logout` clears the stored access and refresh tokens after a successful response.

If a request unexpectedly returns `401`:

1. send `Refresh Session` once;
2. retry the original request;
3. if refresh fails, log in again.

Do not send the same refresh request concurrently or replay an old refresh token. Reuse revokes the token family by design.

## 4. Role switching and separation of duties

MedSync does not allow the same actor to prescribe, bill and dispense the same encounter. The collection therefore includes one-click development logins for:

| Login request | Use it before |
| --- | --- |
| `Login as System Admin` | Organization onboarding and platform administration. |
| `Login as Government Reviewer` | Catalogue governance, price bands, price-exception decisions and national reviews. |
| `Login as Doctor` | Hospital patient registration, encounters, diagnoses, tests and prescriptions. |
| `Login as Cashier` | Invoice creation/correction, payment and refund settlement. |
| `Login as Pharmacy` | Dispensing queue, inventory lookup and dispensing. |
| `Login as Laboratory` | Recording test results. |
| `Login as Hospital Admin` | Staff invitation, hospital reviews, privacy grants and hospital audit. |

These requests use the email variables already supplied in the environment and the shared local `DEV_PASSWORD` that you provide. They work only when the corresponding accounts exist. For the development seeder, the configured password at the time the user was first created is the user's actual password; changing `Seed:Password` later does not reset an existing Identity user.

For a non-seeded account, set `LOGIN_EMAIL` and `LOGIN_PASSWORD`, then use `Login - Current Credentials`. If the account belongs to multiple organizations, add its `organizationId` to that request body before sending it.

## 5. Automatically captured workflow variables

Successful create/list requests capture identifiers for later requests:

| Variable | Captured from | Used by |
| --- | --- | --- |
| `CATALOGUE_ITEM_ID` | Catalogue search/create | Price bands, pricing, prescription and inventory. |
| `PRICE_BAND_ID` | Price-band create/resolve | Publish and expire operations. |
| `PATIENT_ID` | Hospital patient creation | Encounter creation. |
| `ENCOUNTER_ID` | Encounter creation | Diagnosis, tests, prescription and completion. |
| `TEST_ORDER_ID` | Test order | Result entry. |
| `PRESCRIPTION_ID`, `PRESCRIPTION_LINE_ID` | Prescription creation | Invoice creation. |
| `INVOICE_ID`, `INVOICE_LINE_ID` | Invoice creation/list | Payment, price review and dispensing. |
| `PAYMENT_AMOUNT_MINOR` | Invoice total | Payment request. |
| `PRICE_EXCEPTION_REQUEST_ID` | Price-exception request | Government decision. |
| `INVENTORY_BATCH_ID` | Inventory list | Dispensing. |
| `REFUND_ID` | Patient refund list | Cashier settlement. |
| `REVIEW_ID` | Review list | Evidence, access grant and resolution. |

The test scripts update a variable only when the response contains the expected value. A failed or empty list request therefore does not erase a previously captured ID. Check the active environment if a downstream request appears to target an old object.

Every request also sends a generated `X-Correlation-ID`. Copy the response correlation ID when reporting an error or tracing an operation through audit and server logs.

## 6. Recommended end-to-end run order

### 6.1 Standard clinical-to-dispensing journey

1. Send `Readiness`.
2. Login as Doctor.
3. Send `Search Catalogue`; confirm `CATALOGUE_ITEM_ID` was captured.
4. Send `Create Hospital Patient`.
5. Send `Create Encounter`.
6. Send `Add Diagnosis`.
7. Optionally send `Order Test`.
8. Login as Laboratory and send `Record Test Result`.
9. Login as Doctor again and send `Create Prescription` and `Complete Encounter`.
10. Login as Cashier and send `Create Invoice`.
11. Send `Record Payment` if the invoice is within the approved price range.
12. Login as Pharmacy, send `Inventory`, then send `Dispense Invoice`.

The default sample dispenses one unit and finalizes. When the invoice line contains two units, this intentionally exercises partial dispensing and should create a credit note and refund obligation.

### 6.2 Above-ceiling price journey

Set `UNIT_AMOUNT_MINOR` higher than the captured catalogue item's applicable government maximum before creating the invoice. Then:

1. login as Cashier and send `Create Invoice`;
2. choose either `Correct Invoice Line Price`, or send `Request Price Exception`;
3. for an exception, login as Government Reviewer and send `Decide Price Exception`;
4. login as Cashier again and send `Record Payment` only after correction or approval.

The API blocks collection of an unresolved above-ceiling line but does not block clinical treatment.

### 6.3 Patient portal journey

Use `Register Patient` or login as an existing patient, then use the requests under `07 - Patient Portal`.

A patient created by a doctor through `POST /api/v1/patients` is a clinical record and does not automatically have portal credentials. Conversely, self-registration creates a patient account and its patient record. Portal invoice/refund tests require clinical and financial data linked to that exact self-registered patient. Do not attempt to attach another patient's `INVOICE_ID` to a complaint; ownership checks should reject it.

## 7. Endpoint reference: when to use each request

### 7.1 Health and authentication

| Method and endpoint | Access | When to use it |
| --- | --- | --- |
| `GET /health/live` | Anonymous | Process-only liveness probes; it deliberately does not test PostgreSQL. |
| `GET /health/ready` | Anonymous | Before tests/deployment traffic to verify API and database readiness. |
| `POST /api/v1/auth/patients/register` | Anonymous | When a patient creates their own portal identity. Returns a token pair. |
| `POST /api/v1/auth/login` | Anonymous | At session start or when switching MedSync role/tenant context. |
| `POST /api/v1/auth/refresh` | Anonymous with refresh token | Shortly before/after access-token expiry; rotate only once. |
| `POST /api/v1/auth/logout` | Anonymous with refresh token | At explicit sign-out to revoke the refresh token. |
| `PUT /api/v1/auth/password` | Authenticated | When the user changes their password; active refresh sessions are revoked. |
| `GET /api/v1/auth/me` | Authenticated | Immediately after login to verify user, tenant and roles. |

Registration, login and refresh are rate-limited. Do not run those requests repeatedly in a tight collection loop.

### 7.2 Administration

| Method and endpoint | Role | When to use it |
| --- | --- | --- |
| `POST /api/v1/organizations` | System Admin | Onboard a hospital organization, government agency, insurer or supplier; it may create the first hospital. |
| `POST /api/v1/hospitals/{hospitalId}/staff/invitations` | Hospital Admin or System Admin | Add a staff Identity account and hospital membership with one or more roles. |

The current staff invitation creates the account with the supplied temporary password; email delivery and forced first-login reset are later enhancements.

### 7.3 Catalogue and pricing

| Method and endpoint | Role | When to use it |
| --- | --- | --- |
| `GET /api/v1/catalogue/items` | Authenticated | Search active nationally listed medicines and supplies before prescribing, pricing or stocking. |
| `POST /api/v1/catalogue/items` | Government Reviewer or System Admin | Add a medicine/supply that does not already have a national code. |
| `POST /api/v1/government/price-bands` | Government Reviewer | Draft a new effective-dated price range for an item and context. |
| `POST /api/v1/government/price-bands/{id}/publish` | Government Reviewer | Activate a valid draft after reviewing overlap and specificity. |
| `POST /api/v1/government/price-bands/{id}/expire` | Government Reviewer | Stop future use of a published version without rewriting historical invoices. |
| `POST /api/v1/pricing/resolve` | Authenticated | Preview the exact price band that would apply at a hospital, payer and time. Invoice creation resolves again authoritatively. |

### 7.4 Clinical

| Method and endpoint | Role | When to use it |
| --- | --- | --- |
| `POST /api/v1/patients` | Doctor or Hospital Admin | Register a clinical patient and assign an MRN at the active hospital. |
| `POST /api/v1/encounters` | Doctor | Start a visit for a patient already registered at the active hospital. |
| `POST /api/v1/encounters/{id}/diagnoses` | Attending Doctor | Record diagnoses during the visit; add at least one before completion. |
| `POST /api/v1/encounters/{id}/test-orders` | Attending Doctor | Request a laboratory/diagnostic test needed for care. |
| `POST /api/v1/test-orders/{id}/results` | Laboratory or Doctor | Record the result once while the order is still `Ordered`. |
| `POST /api/v1/encounters/{id}/prescriptions` | Attending Doctor | Submit unique, positive-quantity catalogue items for the encounter. |
| `POST /api/v1/encounters/{id}/complete` | Attending Doctor | Close the clinical visit after required diagnosis work is complete. |

### 7.5 Billing and price review

| Method and endpoint | Role | When to use it |
| --- | --- | --- |
| `POST /api/v1/prescriptions/{id}/invoices` | Cashier | Convert every submitted prescription line into a priced invoice once. |
| `GET /api/v1/invoices/{id}` | Authenticated and in scope | Display the current invoice, lines, price snapshots and payment state. |
| `PUT /api/v1/invoice-lines/{id}/price` | Cashier | Correct an unpaid price to at/below the approved maximum. |
| `POST /api/v1/invoice-lines/{id}/price-exception-requests` | Cashier | Escalate a justified above-ceiling charge rather than collecting it directly. |
| `POST /api/v1/government/price-exception-requests/{id}/decision` | Government Reviewer | Approve or reject the exception after reviewing evidence. |
| `POST /api/v1/invoices/{id}/payments` | Cashier | Record cash, transfer, POS/card or insurer authorization after price controls pass. |

Monetary request values are integer minor units. For example, NGN 150.00 is sent as `15000`, not `150.00`.

### 7.6 Pharmacy and refunds

| Method and endpoint | Role | When to use it |
| --- | --- | --- |
| `GET /api/v1/pharmacy/dispensing-queue` | Pharmacy | Find fully paid/authorized invoices that still require dispensing. |
| `GET /api/v1/pharmacy/inventory` | Pharmacy | Select a non-expired batch with available stock before dispensing. |
| `POST /api/v1/invoices/{id}/dispenses` | Pharmacy | Issue batch-level quantities; use `finalize: true` when no more items will be supplied in that dispense. |
| `POST /api/v1/refunds/{id}/settle` | Cashier | Record actual settlement of a pending refund using a traceable reference. |

Finalizing with paid but undispensed value creates the credit note and refund automatically. Do not manufacture a client-side refund calculation.

### 7.7 Patient portal, review and audit

| Method and endpoint | Role | When to use it |
| --- | --- | --- |
| `GET /api/v1/me/care-activity` | Patient | Build the patient's recent-care summary and pending-refund indicator. |
| `GET /api/v1/me/invoices` | Patient | Display only the authenticated patient's invoices. |
| `GET /api/v1/me/refunds` | Patient | Display pending and settled refunds for the authenticated patient. |
| `POST /api/v1/complaints` | Patient | Report a concern, optionally referencing the patient's own invoice/hospital. |
| `GET /api/v1/reviews` | Hospital Admin or Government Reviewer | Load the human fraud-review queue permitted to the active context. |
| `GET /api/v1/reviews/{id}/evidence` | Hospital Admin or Government Reviewer | Examine rule and AI evidence; government identity data remains pseudonymous without a grant. |
| `POST /api/v1/reviews/{id}/patient-access` | Hospital Admin | Grant a specific reviewer 1–168 hours of audited identifiable-patient access. |
| `POST /api/v1/reviews/{id}/resolve` | Hospital Admin or Government Reviewer | Record a human outcome and rationale after investigation. |
| `GET /api/v1/audit-events` | Hospital Admin, Government Reviewer or System Admin | Investigate who performed sensitive business actions and correlate support incidents. |

AI scores and rules supply evidence. They do not automatically convict a provider or resolve a review case.

## 8. Troubleshooting

| Symptom | Likely cause and action |
| --- | --- |
| Collection sends no bearer token | Select the `medsync` environment, then send a successful login and inspect `BEARER_TOKEN`. |
| Staff login returns `401` | Confirm the user was seeded/created and use the password that existed when the Identity account was created. |
| Protected request returns `403` | Login as the role listed for the endpoint; authentication alone is insufficient. |
| Hospital request returns `404` for a known ID | The active token may belong to another hospital, or an old captured ID is still in the environment. |
| Invoice creation reports a missing band | Search/select a seeded item with a published band or create and publish the required band first. |
| Payment reports `price_review_required` | Correct the line or complete the government exception workflow. |
| Dispensing reports `payment_required` | Fully pay the invoice or record insurer authorization first. |
| Numeric request fails validation | Ensure numeric placeholders such as `UNIT_AMOUNT_MINOR` contain digits only and are not blank. |
| Patient cannot see a captured invoice | The invoice must belong to the patient linked to the current patient account. |

For HTTP conventions, errors and deeper client guidance, see the [integration guide](integration-guide.md). For table ownership and relationships, see [entities, tables and relationships](entities-and-relationships.md).
