# MedSync entities, tables and relationships

## 1. Purpose and scope

This document is the data dictionary for the MedSync PostgreSQL model. It describes the entities implemented by Entity Framework Core, their persisted tables, the business meaning of their columns, tenant ownership, cardinality and database constraints.

The current source of truth is:

- domain entities in `src/Domain`;
- Identity and persistence types in `src/Infrastructure/Persistence.cs`;
- the EF Core model snapshot and migrations in `src/Infrastructure/Persistence/Migrations`.

All tables are created in the PostgreSQL `medsync` schema. Names below omit the schema prefix for readability; for example, `Patients` means `medsync."Patients"`.

> **Important:** this guide distinguishes a **logical relationship** from a **physical foreign key**. A logical relationship is represented by an identifier and enforced by application workflow. A physical foreign key is additionally enforced by PostgreSQL. The initial migration creates physical foreign keys for the ASP.NET Core Identity tables and the three aggregate line collections only. See [Section 9](#9-relationship-enforcement-status).

## 2. Shared storage conventions

### 2.1 Base columns

Every domain entity derived from `Entity` has these columns:

| Column | PostgreSQL type | Null | Meaning |
| --- | --- | --- | --- |
| `Id` | `uuid` | No | Application-generated primary key. |
| `CreatedAtUtc` | `timestamp with time zone` | No | UTC creation time. |
| `UpdatedAtUtc` | `timestamp with time zone` | Yes | UTC time of the most recent update. |

Every hospital-owned entity derived from `HospitalEntity` also has:

| Column | PostgreSQL type | Null | Meaning |
| --- | --- | --- | --- |
| `OrganizationId` | `uuid` | No | Owning organization. Logically references `Organizations.Id`. |
| `HospitalId` | `uuid` | No | Owning hospital. Logically references `Hospitals.Id` and drives the global hospital query filter. |

### 2.2 Types and representation

| Domain concept | Storage convention |
| --- | --- |
| Identifier | PostgreSQL `uuid` / .NET `Guid`. |
| Money | `bigint` minor units plus an ISO 4217 currency code. For a two-decimal currency, `520000` represents `5,200.00`. |
| Instant | `timestamp with time zone`, supplied and interpreted as UTC. |
| Calendar date | PostgreSQL `date`, used where no time zone is meaningful, such as birth and medicine expiry dates. |
| Enum | Text containing the .NET enum member name, not its numeric ordinal. |
| JSON payload | Currently stored as `text`; producers and consumers must emit valid JSON. |
| Soft retention | Domain records cannot be hard-deleted through `MedSyncDbContext.SaveChangesAsync`. State transitions are used instead. |

### 2.3 Tenant categories

- **Platform-wide:** national or cross-hospital data, such as patients, catalogue items and price bands.
- **Hospital-owned:** records with mandatory `OrganizationId` and `HospitalId`. A hospital-scoped request receives an automatic `HospitalId` query filter.
- **Contextual oversight:** records whose `OrganizationId` and `HospitalId` are nullable because they may represent national activity or a hospital-specific case.
- **Identity:** ASP.NET Core Identity and refresh-token records.

## 3. Identity, organizations and access

### 3.1 `ApplicationUser` → `AspNetUsers`

Stores credentials and the platform account. Passwords are represented only by Identity's password hash.

| Column(s) | Meaning |
| --- | --- |
| `Id` | User UUID and primary key. |
| `FirstName`, `LastName` | Required display names. |
| `IsActive` | Application-level staff/account activation flag. |
| `UserName`, `NormalizedUserName` | Identity login name and lookup form. `NormalizedUserName` is unique. |
| `Email`, `NormalizedEmail`, `EmailConfirmed` | Email identity and verification state. |
| `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp` | Identity security and concurrency data. |
| `PhoneNumber`, `PhoneNumberConfirmed` | Optional phone identity. |
| `TwoFactorEnabled` | Identity two-factor setting. |
| `LockoutEnd`, `LockoutEnabled`, `AccessFailedCount` | Brute-force protection state. |

Logical relationships: one user may have many `UserMemberships`, refresh tokens, staff actions and optional patient linkage. Identity role relationships are physically implemented by `AspNetUserRoles`.

### 3.2 `Organization` → `Organizations`

Represents an onboarded hospital group, government agency, insurer or supplier.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `Name` | `text` | No | Legal or display name. |
| `Code` | `text` | No | Unique platform organization code. |
| `Type` | enum text | No | `Hospital`, `GovernmentAgency`, `Insurer` or `Supplier`. |
| `Status` | enum text | No | `Pending`, `Active` or `Suspended`. |
| `CountryCode` | `text` | No | Country code; defaults to `NG`. |

Relationships: one organization logically owns many hospitals and user memberships. All hospital-owned transactional entities carry its identifier.

### 3.3 `Hospital` → `Hospitals`

Represents a hospital or facility within an organization.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `OrganizationId` | `uuid` | No | Owning `Organization`. |
| `Name` | `text` | No | Facility name. |
| `Code` | `text` | No | Globally unique hospital code. |
| `StateCode` | `text` | No | State/geographic pricing dimension. |
| `LocalGovernmentArea` | `text` | Yes | More specific geographic pricing dimension. |
| `Level` | enum text | No | `Any`, `Primary`, `Secondary`, `Tertiary` or `RetailPharmacy`. |
| `TimeZoneId` | `text` | No | IANA time-zone identifier; defaults to `Africa/Lagos`. |

Relationships: belongs to one organization and owns many patient registrations, encounters, financial, inventory, dispensing and oversight records.

### 3.4 `UserMembership` → `UserMemberships`

Connects a platform user to an organization and optionally a specific hospital.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `UserId` | `uuid` | No | Member's `AspNetUsers.Id`. |
| `OrganizationId` | `uuid` | No | Membership organization. |
| `HospitalId` | `uuid` | Yes | Hospital context; null permits an organization-level membership. |
| `RolesCsv` | `text` | No | Comma-separated active roles for this membership. |
| `IsActive` | `boolean` | No | Whether login may select this membership. |

The combination `(UserId, OrganizationId, HospitalId)` is unique. Supported application roles are `Patient`, `Doctor`, `Cashier`, `Pharmacy`, `Laboratory`, `HospitalAdmin`, `SystemAdmin` and `GovernmentReviewer`.

### 3.5 `RefreshTokenRecord` → `RefreshTokens`

Stores only a hash of each rotating refresh token.

| Column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `Id` | `uuid` | No | Token-record primary key. |
| `UserId` | `uuid` | No | Token owner. |
| `TokenHash` | `text` | No | Unique SHA-256 hash; the raw token is never persisted. |
| `FamilyId` | `uuid` | No | Rotation family used to revoke all descendants after reuse. |
| `OrganizationId`, `HospitalId` | `uuid` | Yes | Tenant context copied into the resulting access token. |
| `RolesCsv` | `text` | No | Role context retained across refresh. |
| `CreatedAtUtc`, `ExpiresAtUtc` | timestamp | No | Issue and expiry times. |
| `RevokedAtUtc` | timestamp | Yes | Revocation time. |
| `ReplacedByTokenId` | `uuid` | Yes | Next token in the rotation chain. |

### 3.6 `GovernmentAccessGrant` → `GovernmentAccessGrants`

Provides time-limited, audited access to identifiable patient evidence for one review case.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `ReviewerUserId` | `uuid` | No | Government reviewer receiving access. |
| `ReviewCaseId` | `uuid` | No | Case for which access is needed. |
| `PatientId` | `uuid` | No | Patient whose identity may be revealed. |
| `Reason` | `text` | No | Recorded justification. |
| `ExpiresAtUtc` | timestamp | No | End of the grant's validity. |
| `ApprovedByUserId` | `uuid` | No | Approving user. |

## 4. Patient and clinical entities

### 4.1 `Patient` → `Patients`

The cross-hospital patient identity and demographic record.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `UserId` | `uuid` | Yes | Optional patient-portal account. |
| `MedSyncNumber` | `text` | No | Unique platform patient number. |
| `FirstName`, `LastName` | `text` | No | Patient names. |
| `DateOfBirth` | `date` | No | Birth date. |
| `Sex` | `text` | No | Recorded sex value. |
| `PhoneNumber`, `Email` | `text` | Yes | Contact details. |

Relationships: may link to one application user; has many hospital registrations, encounters, invoices, refunds and complaints.

### 4.2 `PatientHospitalRecord` → `PatientHospitalRecords`

Hospital-owned link between a platform patient and the hospital's local medical-record number (MRN).

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PatientId` | `uuid` | No | Platform patient. |
| `MedicalRecordNumber` | `text` | No | Hospital-specific MRN. |

`(HospitalId, MedicalRecordNumber)` is unique, allowing different hospitals to use their own numbering schemes.

### 4.3 `Encounter` → `Encounters`

Hospital-owned patient visit and the root of the clinical-to-financial journey.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PatientId` | `uuid` | No | Patient receiving care. |
| `DoctorUserId` | `uuid` | No | Attending doctor and separation-of-duties actor. |
| `Reason` | `text` | No | Visit reason. |
| `Priority` | `text` | No | Clinical priority; defaults to `Routine`. |
| `Status` | enum text | No | `Created`, `InProgress`, `Completed` or `Cancelled`. |
| `CompletedAtUtc` | timestamp | Yes | Completion time. |

Relationships: belongs to one patient and doctor; has many diagnoses, test orders and prescriptions; invoices refer back to it.

### 4.4 `Diagnosis` → `Diagnoses`

Hospital-owned diagnosis recorded during an encounter.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `EncounterId` | `uuid` | No | Parent encounter. |
| `Code` | `text` | No | Diagnosis code. |
| `Description` | `text` | No | Human-readable diagnosis. |
| `IsPrimary` | `boolean` | No | Whether this is the encounter's primary diagnosis. |
| `RecordedByUserId` | `uuid` | No | Recording clinician. |

### 4.5 `TestOrder` → `TestOrders`

Hospital-owned diagnostic or laboratory request.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `EncounterId` | `uuid` | No | Parent encounter. |
| `TestCode`, `TestName` | `text` | No | Test identifier and name. |
| `ClinicalNote` | `text` | Yes | Clinical context for the laboratory. |
| `Status` | enum text | No | `Ordered`, `Resulted` or `Cancelled`. |
| `OrderedByUserId` | `uuid` | No | Ordering doctor. |

### 4.6 `TestResult` → `TestResults`

Hospital-owned result attached to a test order.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `TestOrderId` | `uuid` | No | Resulted test order. |
| `ResultText` | `text` | No | Human-readable result. |
| `StructuredJson` | `text` | Yes | Optional machine-readable result payload. |
| `IsAbnormal` | `boolean` | No | Abnormal-result indicator. |
| `RecordedByUserId` | `uuid` | No | Laboratory/result-entry user. |

The intended cardinality is zero or one result per test order, although no unique database index currently enforces it.

### 4.7 `Prescription` → `Prescriptions`

Hospital-owned prescription aggregate created from an encounter.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `EncounterId` | `uuid` | No | Source encounter. |
| `PrescribedByUserId` | `uuid` | No | Prescribing doctor. |
| `Status` | enum text | No | `Draft`, `Submitted` or `Cancelled`. |
| `SubmittedAtUtc` | timestamp | Yes | Submission time. |

One prescription physically owns many `PrescriptionLines` through a restrictive foreign key.

### 4.8 `PrescriptionLine` → `PrescriptionLines`

One medicine or supply ordered on a prescription.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PrescriptionId` | `uuid` | No | Parent prescription; physical FK to `Prescriptions.Id`. |
| `CatalogueItemId` | `uuid` | No | National catalogue item. |
| `Quantity` | `integer` | No | Prescribed unit count. |
| `Directions` | `text` | No | Patient/dispensing directions. |

## 5. Catalogue and government pricing

### 5.1 `CatalogueItem` → `CatalogueItems`

National identity for a medicine or medical supply.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `NationalCode` | `text` | No | Unique government/national item code. |
| `Name` | `text` | No | Product or supply name. |
| `Category` | `text` | No | Medicine/supply category. |
| `GenericName`, `Strength`, `Form` | `text` | Yes | Clinical product descriptors. |
| `Unit` | `text` | No | Billable and stock unit. |
| `IsActive` | `boolean` | No | Availability for new operations. |

Relationships: referenced by prescription lines, price bands, invoice lines, inventory batches and stock transactions.

### 5.2 `PriceBand` → `PriceBands`

Immutable, effective-dated government-approved price range for one catalogue item.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `CatalogueItemId` | `uuid` | No | Priced item. |
| `StateCode`, `LocalGovernmentArea` | `text` | Yes | Optional geographic specificity. |
| `FacilityLevel` | enum text | No | Applicable facility level. |
| `PayerType` | `text` | Yes | Optional payer specificity. |
| `MinimumAmountMinor` | `bigint` | No | Approved lower price. |
| `ReferenceAmountMinor` | `bigint` | No | Expected/reference price. |
| `MaximumAmountMinor` | `bigint` | No | Approved ceiling. |
| `Currency` | `text` | No | ISO currency code; defaults to `NGN`. |
| `EffectiveFromUtc`, `EffectiveToUtc` | timestamp | No / Yes | Validity interval. |
| `Version` | `integer` | No | Immutable publication version. |
| `Status` | enum text | No | `Draft`, `Published` or `Expired`. |
| `CreatedByUserId`, `PublishedByUserId` | `uuid` | No / Yes | Government authoring and publishing actors. |
| `PublishedAtUtc` | timestamp | Yes | Publication time. |

Published versions cannot be edited except for prospective expiry. Invoice lines retain the selected band ID, version and numeric snapshot so later catalogue changes cannot rewrite billing history.

## 6. Billing and payment entities

### 6.1 `Invoice` → `Invoices`

Hospital-owned bill generated from a prescription.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PatientId` | `uuid` | No | Billed patient. |
| `EncounterId` | `uuid` | No | Source encounter. |
| `PrescriptionId` | `uuid` | No | Source prescription. |
| `CreatedByUserId` | `uuid` | No | Cashier/invoice creator used for separation of duties. |
| `Status` | enum text | No | `Draft`, `PriceReviewRequired`, `AwaitingPayment`, `PartiallyPaid`, `Paid`, `Adjusted` or `Closed`. |
| `Currency` | `text` | No | ISO currency code. |
| `TotalAmountMinor`, `PaidAmountMinor` | `bigint` | No | Original total and collected/authorized value. |

One invoice physically owns many `InvoiceLines`. It logically has payments, allocations, dispensing records, complaints, credit notes and refunds.

### 6.2 `InvoiceLine` → `InvoiceLines`

One charged prescription item plus the immutable government-price snapshot used at invoice creation.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `InvoiceId` | `uuid` | No | Parent invoice; physical FK to `Invoices.Id`. |
| `PrescriptionLineId` | `uuid` | No | Source prescribed line. |
| `CatalogueItemId` | `uuid` | No | Charged national item. |
| `Quantity` | `integer` | No | Invoiced units. |
| `UnitAmountMinor`, `LineTotalAmountMinor` | `bigint` | No | Charged unit price and line total. |
| `PriceBandId`, `PriceBandVersion` | `uuid`, `integer` | No | Exact resolved government version. |
| `ApprovedMinimumMinor`, `ApprovedReferenceMinor`, `ApprovedMaximumMinor` | `bigint` | No | Immutable resolved range snapshot. |
| `HasApprovedException` | `boolean` | No | Government approval for a price above the ceiling. |

### 6.3 `PriceExceptionRequest` → `PriceExceptionRequests`

Hospital-owned request for government approval of an invoice line above the approved maximum.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `InvoiceLineId` | `uuid` | No | Challenged invoice line. |
| `RequestedByUserId` | `uuid` | No | Requesting hospital user. |
| `Reason` | `text` | No | Supporting justification. |
| `Status` | `text` | No | Decision state; defaults to `Pending`. |
| `DecidedByUserId`, `DecidedAtUtc` | `uuid`, timestamp | Yes | Government decision actor and time. |
| `DecisionNote` | `text` | Yes | Explanation of the decision. |

### 6.4 `Payment` → `Payments`

Hospital-owned evidence of received money or insurer authorization.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `InvoiceId` | `uuid` | No | Paid invoice. |
| `RecordedByUserId` | `uuid` | No | Cashier/payment recorder. |
| `Method` | enum text | No | `Cash`, `Transfer`, `PosCard` or `InsurerAuthorization`. |
| `AmountMinor` | `bigint` | No | Payment/authorization value. |
| `Currency` | `text` | No | ISO currency code. |
| `ExternalReference` | `text` | No | External or cashier reference, unique within a hospital. |
| `ReceiptNumber` | `text` | No | Generated receipt number. |

### 6.5 `PaymentAllocation` → `PaymentAllocations`

Associates payment value with an invoice. It preserves a future path to allocating one payment across multiple invoices.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PaymentId` | `uuid` | No | Source payment. |
| `InvoiceId` | `uuid` | No | Receiving invoice. |
| `AmountMinor` | `bigint` | No | Allocated value. |

## 7. Inventory, dispensing and refunds

### 7.1 `InventoryBatch` → `InventoryBatches`

Hospital-owned stock batch for one catalogue item.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `CatalogueItemId` | `uuid` | No | Stocked item. |
| `BatchNumber` | `text` | No | Manufacturer/supplier batch identifier. |
| `ExpiryDate` | `date` | No | Expiry date. |
| `QuantityOnHand` | `integer` | No | Current units available. |
| `Version` | `bigint` | No | Optimistic-concurrency token. |

`(HospitalId, CatalogueItemId, BatchNumber)` is unique. Workflow rules prevent expired-batch use and negative stock.

### 7.2 `StockTransaction` → `StockTransactions`

Append-oriented inventory movement ledger.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `InventoryBatchId` | `uuid` | No | Changed batch. |
| `CatalogueItemId` | `uuid` | No | Item copied for reporting and verification. |
| `QuantityDelta` | `integer` | No | Positive receipt/adjustment or negative dispensing movement. |
| `Reason` | `text` | No | Movement reason. |
| `ReferenceId` | `uuid` | No | Business object that caused the movement. |
| `PerformedByUserId` | `uuid` | No | Responsible user. |

### 7.3 `Dispense` → `Dispenses`

Hospital-owned fulfillment aggregate for a paid or insurer-authorized invoice.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `InvoiceId` | `uuid` | No | Invoice being fulfilled. |
| `DispensedByUserId` | `uuid` | No | Pharmacy user and separation-of-duties actor. |
| `Status` | enum text | No | `Draft`, `Partial` or `Completed`. |
| `FinalizedAtUtc` | timestamp | Yes | Finalization time. |

One dispense physically owns many `DispenseLines`.

### 7.4 `DispenseLine` → `DispenseLines`

Actual quantity issued from one stock batch against one invoice line.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `DispenseId` | `uuid` | No | Parent dispense; physical FK to `Dispenses.Id`. |
| `InvoiceLineId` | `uuid` | No | Fulfilled invoice line. |
| `InventoryBatchId` | `uuid` | No | Supplying stock batch. |
| `QuantityDispensed` | `integer` | No | Units issued. |

The service sums prior dispense lines to prevent fulfillment beyond the invoiced quantity.

### 7.5 `CreditNote` → `CreditNotes`

Immutable financial correction created when paid invoice value is not dispensed.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `InvoiceId` | `uuid` | No | Corrected invoice. |
| `Number` | `text` | No | Credit-note reference. |
| `AmountMinor` | `bigint` | No | Value credited. |
| `Reason` | `text` | No | Correction reason. |

### 7.6 `Refund` → `Refunds`

Hospital-owned obligation and later settlement of a credit note.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PatientId`, `InvoiceId`, `CreditNoteId` | `uuid` | No | Beneficiary, source invoice and source credit note. |
| `AmountMinor` | `bigint` | No | Refund value. |
| `Currency` | `text` | No | ISO currency code. |
| `Status` | enum text | No | `Pending`, `Settled` or `Cancelled`. |
| `SettledByUserId`, `SettledAtUtc` | `uuid`, timestamp | Yes | Settlement actor and time. |
| `SettlementReference` | `text` | Yes | Cash, bank or gateway settlement reference. |

## 8. Complaints, fraud oversight, AI and audit

### 8.1 `Complaint` → `Complaints`

Patient-reported concern that can be national/general or linked to a hospital invoice.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `PatientId` | `uuid` | No | Complainant. |
| `HospitalId`, `InvoiceId` | `uuid` | Yes | Optional hospital and invoice context. |
| `Subject`, `Description` | `text` | No | Complaint summary and details. |
| `Status` | enum text | No | `Open`, `Investigating`, `Resolved` or `Rejected`. |

### 8.2 `RuleFinding` → `RuleFindings`

Result of a deterministic policy or fraud-control rule.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `OrganizationId`, `HospitalId` | `uuid` | Yes | Optional tenant context. |
| `EntityType`, `EntityId` | `text`, `uuid` | No | Polymorphic subject of the finding. |
| `RuleCode` | `text` | No | Stable machine-readable rule identifier. |
| `Severity` | `text` | No | Severity label. |
| `Message` | `text` | No | Human explanation. |
| `BlocksAction` | `boolean` | No | Whether policy must stop the attempted financial/operational action. |

`EntityType` plus `EntityId` is a polymorphic logical reference and therefore is not a conventional foreign key.

### 8.3 `OutboxMessage` → `OutboxMessages`

Durable transactional-outbox work item for non-blocking AI risk scoring.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `Type` | `text` | No | Event/message type. |
| `PayloadJson` | `text` | No | Pseudonymized scoring payload. |
| `CorrelationId` | `text` | No | End-to-end trace and scoring idempotency identifier. |
| `Status` | `text` | No | Delivery state; defaults to `Pending`. |
| `AttemptCount` | `integer` | No | Number of delivery attempts. |
| `AvailableAtUtc` | timestamp | No | Earliest retry/delivery time. |
| `ProcessedAtUtc` | timestamp | Yes | Successful processing time. |
| `LastError` | `text` | Yes | Most recent failure summary. |

An index on `(Status, AvailableAtUtc)` supports the worker's pending-message poll.

### 8.4 `RiskAssessment` → `RiskAssessments`

Immutable evidence returned by the simulator or external FastAPI-compatible model.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `OrganizationId`, `HospitalId` | `uuid` | Yes | Optional tenant context. |
| `EntityType`, `EntityId` | `text`, `uuid` | No | Scored business entity. |
| `RiskScore` | `double precision` | No | Normalized model score. |
| `RiskBand` | enum text | No | `Low`, `Medium`, `High` or `Critical`. |
| `ModelName`, `ModelVersion` | `text` | No | Model lineage. |
| `ReasonCodesJson` | `text` | No | Machine-readable reasons. |
| `Explanation` | `text` | Yes | Human-readable explanation. |
| `ExpectedAmountMinor` | `bigint` | Yes | Model-estimated expected price, when supported. |
| `Confidence` | `double precision` | Yes | Model confidence, when supported. |
| `CorrelationId` | `text` | No | Unique scoring/idempotency correlation ID. |
| `ScoredAtUtc` | timestamp | No | Model scoring time. |

A high score is evidence for human review, not an automatic fraud verdict.

### 8.5 `ReviewCase` → `ReviewCases`

Human fraud-investigation workflow.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `OrganizationId`, `HospitalId` | `uuid` | Yes | Optional tenant context. |
| `Reference` | `text` | No | Human-facing case reference. |
| `EntityType`, `EntityId` | `text`, `uuid` | No | Polymorphic subject under review. |
| `Status` | enum text | No | `New`, `Assigned`, `Investigating` or `Resolved`. |
| `Outcome` | enum text | No | `None`, `Cleared`, `PolicyViolation`, `ConfirmedFraud` or `InsufficientEvidence`. |
| `AssignedToUserId`, `ResolvedByUserId` | `uuid` | Yes | Investigator and resolver. |
| `ResolutionNote` | `text` | Yes | Human decision rationale. |

Human outcomes can later become supervised-learning labels after governance and quality checks.

### 8.6 `AuditEvent` → `AuditEvents`

Append-only trace of security-sensitive and business actions.

| Business column | Type | Null | Meaning |
| --- | --- | --- | --- |
| `OrganizationId`, `HospitalId`, `UserId` | `uuid` | Yes | Tenant and actor context. |
| `Action` | `text` | No | Performed action. |
| `EntityType` | `text` | No | Subject type. |
| `EntityId` | `uuid` | Yes | Optional subject ID. |
| `CorrelationId` | `text` | No | Request/operation trace ID. |
| `MetadataJson` | `text` | Yes | Additional structured evidence. |

Audit events cannot be updated and no domain record can be hard-deleted through the DbContext.

## 9. Relationship enforcement status

### 9.1 Physical PostgreSQL foreign keys in the initial migration

| Child column | Parent | Cardinality | Delete behavior |
| --- | --- | --- | --- |
| `PrescriptionLines.PrescriptionId` | `Prescriptions.Id` | many-to-one | `RESTRICT` |
| `InvoiceLines.InvoiceId` | `Invoices.Id` | many-to-one | `RESTRICT` |
| `DispenseLines.DispenseId` | `Dispenses.Id` | many-to-one | `RESTRICT` |
| `AspNetRoleClaims.RoleId` | `AspNetRoles.Id` | many-to-one | `CASCADE` |
| `AspNetUserClaims.UserId` | `AspNetUsers.Id` | many-to-one | `CASCADE` |
| `AspNetUserLogins.UserId` | `AspNetUsers.Id` | many-to-one | `CASCADE` |
| `AspNetUserRoles.UserId` | `AspNetUsers.Id` | many-to-one | `CASCADE` |
| `AspNetUserRoles.RoleId` | `AspNetRoles.Id` | many-to-one | `CASCADE` |
| `AspNetUserTokens.UserId` | `AspNetUsers.Id` | many-to-one | `CASCADE` |

### 9.2 Logical application-enforced relationships

The following are intentionally shown in the domain ERD and used by workflows, but the initial migration does not yet create PostgreSQL foreign-key constraints for them:

- organization and hospital ownership IDs;
- user/actor IDs outside the standard Identity join tables;
- patient → registration, encounter, invoice, refund and complaint;
- encounter → diagnosis, test order, prescription and invoice;
- test order → result;
- catalogue item → prescription line, price band, invoice line, inventory batch and stock transaction;
- prescription line → invoice line;
- price band → invoice-line snapshot;
- invoice/invoice line → exception, payment, allocation, dispense, credit note, refund and complaint;
- inventory batch → stock transaction and dispense line;
- credit note → refund;
- review case/patient/user → government access grant;
- polymorphic oversight links represented by `(EntityType, EntityId)`.

These links are currently validated through service lookups, tenant checks and aggregate workflow rules. Engineers adding database foreign keys should choose delete behavior deliberately. For clinical, financial, oversight and audit data, `RESTRICT`/`NO ACTION` is normally appropriate because MedSync forbids destructive cascading.

## 10. Relationship diagrams

### 10.1 Core care-to-refund flow

```mermaid
erDiagram
    ORGANIZATION ||--o{ HOSPITAL : "owns"
    ASPNET_USERS ||--o{ USER_MEMBERSHIP : "has"
    ORGANIZATION ||--o{ USER_MEMBERSHIP : "contains"
    HOSPITAL o|--o{ USER_MEMBERSHIP : "scopes"

    PATIENT ||--o{ PATIENT_HOSPITAL_RECORD : "registered as"
    HOSPITAL ||--o{ PATIENT_HOSPITAL_RECORD : "assigns MRN"
    PATIENT ||--o{ ENCOUNTER : "receives care"
    HOSPITAL ||--o{ ENCOUNTER : "hosts"
    ENCOUNTER ||--o{ DIAGNOSIS : "has"
    ENCOUNTER ||--o{ TEST_ORDER : "has"
    TEST_ORDER ||--o| TEST_RESULT : "produces"
    ENCOUNTER ||--o{ PRESCRIPTION : "produces"
    PRESCRIPTION ||--|{ PRESCRIPTION_LINE : "contains"
    CATALOGUE_ITEM ||--o{ PRESCRIPTION_LINE : "identifies"

    CATALOGUE_ITEM ||--o{ PRICE_BAND : "priced by"
    PRESCRIPTION ||--o| INVOICE : "billed as"
    INVOICE ||--|{ INVOICE_LINE : "contains"
    PRESCRIPTION_LINE ||--o| INVOICE_LINE : "becomes"
    PRICE_BAND ||--o{ INVOICE_LINE : "snapshotted on"
    INVOICE_LINE ||--o{ PRICE_EXCEPTION_REQUEST : "may require"
    INVOICE ||--o{ PAYMENT : "paid by"
    PAYMENT ||--o{ PAYMENT_ALLOCATION : "allocated through"

    CATALOGUE_ITEM ||--o{ INVENTORY_BATCH : "stocked as"
    INVENTORY_BATCH ||--o{ STOCK_TRANSACTION : "moves through"
    INVOICE ||--o{ DISPENSE : "fulfilled by"
    DISPENSE ||--|{ DISPENSE_LINE : "contains"
    INVOICE_LINE ||--o{ DISPENSE_LINE : "fulfilled by"
    INVENTORY_BATCH ||--o{ DISPENSE_LINE : "supplies"
    INVOICE ||--o{ CREDIT_NOTE : "corrected by"
    CREDIT_NOTE ||--o| REFUND : "creates"
    PATIENT ||--o{ REFUND : "receives"
```

Solid conceptual links in this diagram do not imply that a physical PostgreSQL foreign key exists; consult Section 9 before changing schema or delete behavior.

### 10.2 Fraud, review and access flow

```mermaid
flowchart LR
    Event["Prescription, invoice, payment, dispense or complaint"]
    Finding["RuleFinding"]
    Outbox["OutboxMessage"]
    Scoring["AI scoring service"]
    Risk["RiskAssessment"]
    Case["ReviewCase"]
    Grant["GovernmentAccessGrant"]
    Patient["Identifiable patient evidence"]
    Audit["AuditEvent"]

    Event --> Finding
    Event --> Outbox
    Outbox --> Scoring
    Scoring --> Risk
    Finding --> Case
    Risk --> Case
    Case --> Grant
    Grant --> Patient
    Event --> Audit
    Case --> Audit
    Grant --> Audit
```

## 11. Unique indexes and concurrency controls

| Table | Constraint/index | Purpose |
| --- | --- | --- |
| `Organizations` | unique `Code` | Stable organization lookup. |
| `Hospitals` | unique `Code` | Stable hospital lookup. |
| `UserMemberships` | unique `(UserId, OrganizationId, HospitalId)` | Prevent duplicate membership context. |
| `Patients` | unique `MedSyncNumber` | National platform patient identity. |
| `PatientHospitalRecords` | unique `(HospitalId, MedicalRecordNumber)` | Prevent duplicate MRNs inside a hospital. |
| `CatalogueItems` | unique `NationalCode` | National catalogue identity. |
| `Payments` | unique `(HospitalId, ExternalReference)` | Payment idempotency within a hospital. |
| `InventoryBatches` | unique `(HospitalId, CatalogueItemId, BatchNumber)` | Unique stock batch identity within a hospital. |
| `InventoryBatches` | concurrency token `Version` | Detect conflicting stock updates. |
| `RiskAssessments` | unique `CorrelationId` | Scoring idempotency. |
| `OutboxMessages` | index `(Status, AvailableAtUtc)` | Efficient retry/pending work lookup. |
| `RefreshTokens` | unique `TokenHash` | Prevent duplicate stored tokens and speed validation. |
| Identity tables | standard normalized-name, email and relationship indexes | ASP.NET Core Identity lookup and uniqueness behavior. |

## 12. ASP.NET Core Identity support tables

These framework-managed tables complement `AspNetUsers`:

| Table | Purpose and principal columns |
| --- | --- |
| `AspNetRoles` | Role definitions: `Id`, `Name`, `NormalizedName`, `ConcurrencyStamp`. |
| `AspNetUserRoles` | Many-to-many join between users and roles; composite PK `(UserId, RoleId)`. |
| `AspNetUserClaims` | User claim rows: integer `Id`, `UserId`, `ClaimType`, `ClaimValue`. |
| `AspNetRoleClaims` | Role claim rows: integer `Id`, `RoleId`, `ClaimType`, `ClaimValue`. |
| `AspNetUserLogins` | External-login identities; composite PK `(LoginProvider, ProviderKey)`. |
| `AspNetUserTokens` | Identity-provider tokens; composite PK `(UserId, LoginProvider, Name)`. |

Identity support rows cascade when their parent Identity user or role is removed. This framework behavior is separate from MedSync's prohibition on hard-deleting domain, clinical, financial, fraud-review and audit records.

## 13. Maintaining this document

When an entity or relationship changes:

1. update the domain entity and explicit EF configuration;
2. create and review an EF Core migration;
3. verify physical foreign keys, indexes, nullability and delete behavior in the generated migration;
4. update this data dictionary and both diagrams;
5. run unit, integration and architecture tests;
6. apply the migration first in a disposable or staging PostgreSQL database.

To inspect the current EF model, compare `MedSyncDbContextModelSnapshot.cs` with `Persistence.cs`. The migration is the source of truth for what a newly provisioned database will physically enforce.
