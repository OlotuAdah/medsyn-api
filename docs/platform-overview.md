# MedSync platform overview

## 1. Purpose

MedSync is a multi-hospital healthcare accountability platform. It connects the clinical decision, approved medicine pricing, patient billing, payment, pharmacy dispensing, refund and fraud-review records into one traceable care journey.

The platform addresses a recurring problem in hospital care: a patient may be charged before treatment for medicines or supplies that are overpriced, unnecessary, duplicated or never issued. The records needed to identify the problem are commonly divided between a doctor, cashier, pharmacy, insurer and regulator. That fragmentation makes correction slow and makes deliberate collusion difficult to investigate.

MedSync creates a single evidence chain without allowing an AI model or a payment process to control the doctor's clinical decision.

## 2. Product principles

MedSync is designed around the following principles:

1. Clinical treatment must not wait for AI scoring.
2. Doctors control diagnoses and prescriptions; cashiers cannot rewrite clinical orders.
3. Cashiers can only charge against submitted prescription lines.
4. Government-approved price bands are enforced by deterministic rules.
5. The pharmacy records what was actually supplied, including the batch and quantity.
6. A paid but undispensed item creates a traceable credit note and refund obligation.
7. AI scores are investigation leads, never automatic fraud verdicts.
8. Confirmed outcomes require authorized human review.
9. Hospital data is tenant-isolated, and government access is pseudonymous by default.
10. Medical, financial, review and audit records are retained rather than hard-deleted.

## 3. Current platform boundary

The current production slice implements:

- patient registration and platform identity;
- hospital-specific medical record numbers;
- encounters, diagnoses, test orders and test results;
- prescriptions tied to national catalogue items;
- government price-band creation, publication, resolution and expiration;
- prescription-based invoicing and price correction;
- government-controlled price exceptions;
- cash, transfer, POS/card and insurer-authorization payment recording;
- pharmacy inventory lookup and batch-level dispensing;
- automatic credit notes and refund obligations for undispensed items;
- patient complaints and care-activity views;
- deterministic fraud rules, AI risk assessments and human review cases;
- append-only auditing, shared-schema tenancy and role authorization.

Full insurer claims adjudication, supplier procurement, board reporting, public hospital ranking and trained-model development are later platform modules. The current data model preserves the evidence those modules will require.

## 4. Users and responsibilities

| User | Primary responsibilities | Important restrictions |
| --- | --- | --- |
| Patient | Register, authenticate, view invoices/care/refunds and lodge complaints. | Can only view records linked to their own platform patient identity. |
| Doctor | Register hospital patients, open encounters, diagnose, order tests and prescribe. | Cannot invoice, collect payment for or dispense the same encounter. |
| Laboratory staff | Record a result for an ordered test. | Cannot change the doctor's test order or create billing lines. |
| Cashier | Create invoices, correct prices, record payments, request price exceptions and settle refunds. | Cannot invent invoice items, exceed prescribed quantities or collect an unapproved above-ceiling amount. |
| Pharmacy staff | View authorized dispensing work, inspect inventory and record actual quantities issued. | Cannot dispense before full payment/authorization or dispense the same case they prescribed or billed. |
| Hospital administrator | Invite staff, review hospital cases, view audit activity and approve time-limited government access. | Cannot approve an above-ceiling government price exception. |
| Government reviewer | Manage catalogue pricing, decide price exceptions, review national risk cases and resolve investigations. | Sees pseudonymous patient evidence unless a hospital grants case-specific access. |
| System administrator | Onboard organizations and bootstrap platform access. | Does not make clinical or fraud-investigation decisions merely by being a platform administrator. |

One account may have multiple legitimate roles, but MedSync enforces separation of duties at the case level. A user's role assignment therefore does not permit that user to prescribe, bill and dispense the same encounter.

## 5. Platform context

```mermaid
flowchart LR
    Patient["Patient / caregiver"]
    Clinical["Doctor and laboratory"]
    Revenue["Cashier"]
    Pharmacy["Pharmacy and inventory"]
    Hospital["Hospital administration"]
    Government["Government oversight"]
    AI["AI risk-scoring service"]
    DB[("MedSync PostgreSQL")]

    Patient -->|"registration, complaints, portal"| API["MedSync API"]
    Clinical -->|"encounters, diagnoses, tests, prescriptions"| API
    Revenue -->|"invoices, payments, refunds"| API
    Pharmacy -->|"inventory and dispensing"| API
    Hospital -->|"staff and case review"| API
    Government -->|"price bands and investigation"| API
    API --> DB
    DB -->|"transactional outbox"| Worker["Risk outbox worker"]
    Worker -->|"pseudonymized scoring request"| AI
    AI -->|"score, reasons, model version"| Worker
    Worker --> DB
```

## 6. End-to-end care journey

### 6.1 Clinical stage

1. A patient registers directly or a doctor/hospital administrator creates a hospital patient record.
2. A doctor opens an encounter. The patient must already have a record at that hospital.
3. The attending doctor records diagnoses and optionally orders tests.
4. Laboratory staff or the doctor records the test result.
5. The attending doctor submits a prescription containing unique national catalogue items, positive quantities and directions.
6. Submitting the prescription writes a risk-scoring outbox event. The clinical transaction succeeds without waiting for AI.

### 6.2 Pricing and payment stage

1. A cashier creates an invoice from every prescription line exactly once.
2. MedSync resolves the applicable published price band using item, effective date, geography, facility level and payer context.
3. Each invoice line permanently stores the selected price-band ID, version, minimum, reference and maximum.
4. A price above the maximum changes the invoice to `PriceReviewRequired` and blocks payment.
5. The cashier can correct the line at or below the ceiling, or request a government exception.
6. Payment can be recorded only after all blocking lines are corrected or approved.
7. Partial payments produce `PartiallyPaid`; the invoice becomes `Paid` only at the full total.

Clinical treatment remains independent from this price-review process. A blocked invoice line does not instruct a doctor to stop treatment.

### 6.3 Dispensing and refund stage

1. Only `Paid` or previously adjusted invoices appear in the dispensing queue.
2. Pharmacy staff select the invoice line, inventory batch and actual issued quantity.
3. MedSync rejects a mismatched item, expired batch, insufficient stock or quantity above the invoice.
4. Every issue creates a negative stock transaction tied to the dispensing reference.
5. When the pharmacy finalizes a partially fulfilled invoice, MedSync calculates the undispensed value from invoice-line unit prices.
6. The same database transaction creates a credit note, a pending refund and a `BILLED_NOT_DISPENSED` finding.
7. A cashier settles the refund using an external settlement reference.

## 7. Price governance

A price band contains:

- national catalogue item;
- optional state and local-government scope;
- facility level (`Any`, `Primary`, `Secondary`, `Tertiary` or `RetailPharmacy`);
- optional payer type;
- minimum, reference and maximum amounts in minor currency units;
- currency, effective start/end and version;
- draft, published or expired status;
- publishing identity and timestamp.

Resolution prefers the most specific valid band in this order of specificity:

1. local-government scope;
2. state scope;
3. facility-level scope;
4. payer scope;
5. effective date and version as tie-breakers.

The system prevents equally specific published bands from overlapping for the same period. A published version is immutable except for prospective expiration. Historical invoices therefore retain the rules that applied when they were created.

## 8. Rules versus AI

Deterministic rules are used when the system can know the answer from the current transaction:

- role and tenant authorization;
- separation of duties;
- price ceiling and effective-date enforcement;
- item and quantity matching;
- duplicate active invoice prevention;
- payment authorization before dispensing;
- inventory, expiry and quantity checks;
- billed-versus-dispensed refund calculation.

AI is used for patterns that depend on history, relationships or combinations of otherwise valid events:

- repeated doctor–patient–cashier–pharmacy relationships;
- unusual prices that remain technically inside an approved range;
- anomalous prescription or utilization patterns;
- repeated behaviour across hospitals;
- potential collusion networks and coordinated activity.

The AI boundary is described in [AI scoring service](ai-scoring.md).

## 9. Tenant isolation and patient privacy

MedSync uses one PostgreSQL database and one application schema. Hospital-owned records carry both `OrganizationId` and `HospitalId`. EF Core query filters automatically restrict normal hospital requests to the `hospital_id` claim in the access token.

Government and system roles can operate without a hospital claim for authorized national workflows. That technical ability is narrowed at the service layer:

- hospital administrators can see only review cases belonging to their hospital;
- government reviewers receive a stable pseudonym instead of a patient identity by default;
- a hospital administrator may grant a named government reviewer access to one case for 1–168 hours;
- identifiable and pseudonymous evidence views are both written to the audit log.

The current implementation is an application-level privacy control. A production deployment should add database roles, encrypted backups, key management, network segmentation, formal retention rules and jurisdiction-specific consent/legal review.

## 10. Important lifecycle states

| Aggregate | States |
| --- | --- |
| Encounter | `Created`, `InProgress`, `Completed`, `Cancelled` |
| Test order | `Ordered`, `Resulted`, `Cancelled` |
| Prescription | `Draft`, `Submitted`, `Cancelled` |
| Price band | `Draft`, `Published`, `Expired` |
| Invoice | `Draft`, `PriceReviewRequired`, `AwaitingPayment`, `PartiallyPaid`, `Paid`, `Adjusted`, `Closed` |
| Dispense | `Draft`, `Partial`, `Completed` |
| Refund | `Pending`, `Settled`, `Cancelled` |
| Complaint | `Open`, `Investigating`, `Resolved`, `Rejected` |
| Review | `New`, `Assigned`, `Investigating`, `Resolved` |
| Review outcome | `Cleared`, `PolicyViolation`, `ConfirmedFraud`, `InsufficientEvidence` |

## 11. Success and impact measures

Recommended production metrics include:

- percentage of invoice lines resolved to a valid price band;
- blocked above-ceiling amount and corrected amount;
- time from prescription to payment authorization;
- billed-versus-dispensed match rate;
- value and age of pending patient refunds;
- stock variance and expired-stock rejection count;
- AI scoring delivery success and latency;
- percentage of AI alerts reviewed by humans;
- confirmed-case precision by model version and reason code;
- complaint resolution time;
- tenant-access and privileged-evidence audit exceptions.

Unreviewed AI scores must not be included in public hospital rankings or presented as confirmed fraud.

## 12. Related documentation

- [Backend architecture](backend.md)
- [AI scoring service](ai-scoring.md)
- [Integration guide](integration-guide.md)
