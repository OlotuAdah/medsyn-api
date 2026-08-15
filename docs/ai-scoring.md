# MedSync AI scoring service

## 1. Purpose and safety boundary

MedSync uses AI to prioritize suspicious healthcare activity for human investigation. The model is not used to diagnose a patient, select treatment, reject a prescription, stop dispensing, determine guilt or automatically publish a hospital ranking.

The core boundary is:

- deterministic rules enforce facts and government policy synchronously;
- AI evaluates historical or relational patterns asynchronously;
- a high score creates an investigation case;
- only an authorized human reviewer records an outcome.

AI service downtime therefore cannot roll back or delay a prescription, invoice, payment, dispensing record or complaint.

## 2. Why AI is necessary

### 2.1 Collusion and relationship patterns

A rule can block one user from prescribing and billing the same encounter. It cannot reliably identify a group of different accounts that repeatedly route patients, prescriptions, payments and dispensing among themselves while each transaction remains individually valid.

A trained model can use graph or historical aggregates to identify unusually dense doctor–patient–cashier–pharmacy relationships, repeated timing patterns and coordinated activity across cases or hospitals.

### 2.2 Contextual price anomalies

The government maximum is a deterministic ceiling and must remain a rule. Fraud can still occur inside that ceiling: a facility may repeatedly charge at the maximum for diagnoses, products or patient groups that historically cluster near the reference price.

An AI service can estimate an expected contextual price and confidence using historical hospital, geography, payer, product and utilization patterns. The prediction is supporting evidence; it never replaces the published price band.

### 2.3 Abnormal prescribing and utilization

Simple thresholds produce large numbers of false alerts because healthcare usage varies by diagnosis, specialty, patient mix, season and facility level. A model can compare combinations of prescription size, item mix, repeated providers and patient history against learned peer patterns.

The model must not infer that an unusual clinical decision is fraudulent. Its output asks a reviewer to examine the evidence.

## 3. Architecture

```mermaid
sequenceDiagram
    participant User as "Doctor / cashier / pharmacy / patient"
    participant API as "MedSync API"
    participant DB as "PostgreSQL"
    participant Worker as "OutboxRiskWorker"
    participant Scorer as "FastAPI scoring service"
    participant Reviewer as "Human reviewer"

    User->>API: "Submit business transaction"
    API->>DB: "Business records + audit + outbox message"
    DB-->>API: "Atomic commit"
    API-->>User: "Successful response"
    loop "Every 5 seconds"
        Worker->>DB: "Read up to 20 available pending messages"
        Worker->>Scorer: "POST /v1/risk-scores"
        alt "Score returned"
            Scorer-->>Worker: "Score, reasons, model metadata"
            Worker->>DB: "RiskAssessment + optional ReviewCase + processed outbox"
        else "Timeout or error"
            Worker->>DB: "Keep pending; increment attempt; schedule backoff"
        end
    end
    Reviewer->>API: "Inspect evidence and record human outcome"
    API->>DB: "Reviewed label + audit event"
```

The business record and outbox event are written by the same EF Core `SaveChanges` operation. This transactional-outbox pattern prevents the API from committing a transaction while silently losing its scoring request.

## 4. Events currently scored

The API creates an outbox request for these events:

| Entity type | Trigger | Current feature fields |
| --- | --- | --- |
| `Prescription` | Doctor submits a prescription. | `patientId`, `encounterId`, `items` count. |
| `Invoice` | Cashier creates an invoice. | `patientId`, `encounterId`, `totalAmountMinor`, line count, cashier ID and prescriber ID. |
| `Payment` | Cashier records a payment or insurer authorization. | `patientId`, invoice ID, amount, method and cashier ID. |
| `Dispense` | Pharmacy records full or partial dispensing. | `patientId`, invoice total, finalize flag, dispenser ID, cashier ID and prescriber ID. |
| `Complaint` | Patient submits a complaint. | Patient ID, optional hospital/invoice IDs and subject. |

Internal UUIDs act as stable pseudonymous linkage keys. Direct patient names, email addresses, phone numbers, birth dates, test results, diagnoses and free-text clinical notes are not sent by these events. The complaint subject is currently included and must be treated as potentially sensitive text; a production feature pipeline should preferably map it to controlled categories before external scoring.

All IDs and feature payloads remain sensitive healthcare data even when names are absent. The scoring service must operate inside the approved security and data-processing boundary.

## 5. HTTP contract

### 5.1 Endpoint

```http
POST /v1/risk-scores
Content-Type: application/json
```

The MedSync HTTP client uses the origin configured by `RiskScoring:BaseUrl`, a five-second request timeout and the standard .NET HTTP resilience handler.

### 5.2 Request

```json
{
  "correlationId": "ab2c8d5b6a2c4d88:01d45c9254e24a3bb08ab9422c75872e",
  "entityType": "Invoice",
  "entityId": "01d45c92-54e2-4a3b-b08a-b9422c75872e",
  "organizationId": "bb4e652b-1617-435c-9b7a-a364f1b8f444",
  "hospitalId": "10f81288-a5a0-4e62-af63-dd0bcfae36ae",
  "features": {
    "patientId": "19c18f3a-5d67-4a70-9ea7-b0ca57dbe6c5",
    "encounterId": "3c3c6874-b118-4b82-8536-af78ce4db711",
    "totalAmountMinor": 2460000,
    "lineCount": 3,
    "cashierUserId": "9227c6f0-4dc8-49aa-b789-d320d5dfaf50",
    "prescriberUserId": "a428a209-f3e5-4a5b-9098-d96f60ab3cca"
  }
}
```

Field definitions:

| Field | Type | Required | Meaning |
| --- | --- | --- | --- |
| `correlationId` | string | Yes | Idempotency and trace key generated by MedSync. |
| `entityType` | string | Yes | `Prescription`, `Invoice`, `Payment`, `Dispense` or `Complaint`. |
| `entityId` | UUID | Yes | Entity being scored. |
| `organizationId` | UUID/null | No | Owning organization where applicable. |
| `hospitalId` | UUID/null | No | Owning hospital where applicable. |
| `features` | object | Yes | Event-specific pseudonymous/raw numerical features. |

The model service should treat `correlationId` as an idempotency key and return the same persisted response if MedSync retries the request.

### 5.3 Response

```json
{
  "scoreId": "score-20260815-00001231",
  "riskScore": 0.82,
  "riskBand": "High",
  "modelName": "medsync-collusion-ensemble",
  "modelVersion": "2026.08.1",
  "reasonCodes": [
    "DENSE_PROVIDER_CASHIER_RELATIONSHIP",
    "UNUSUAL_PRICE_FOR_PEER_GROUP"
  ],
  "explanation": "Provider and cashier interaction frequency is above the peer baseline.",
  "expectedAmountMinor": 2180000,
  "confidence": 0.77,
  "scoredAtUtc": "2026-08-15T10:42:11.417Z",
  "correlationId": "ab2c8d5b6a2c4d88:01d45c9254e24a3bb08ab9422c75872e"
}
```

Field requirements:

| Field | Type | Required | Rules |
| --- | --- | --- | --- |
| `scoreId` | string | Yes | Unique external scoring record ID. |
| `riskScore` | number | Yes | Inclusive range `0.0`–`1.0`. |
| `riskBand` | string enum | Yes | `Low`, `Medium`, `High` or `Critical`. |
| `modelName` | string | Yes | Stable model/product identifier. |
| `modelVersion` | string | Yes | Immutable deployed model version. |
| `reasonCodes` | string array | Yes | Stable, documented machine-readable factors. |
| `explanation` | string/null | No | Concise reviewer-facing interpretation; not a verdict. |
| `expectedAmountMinor` | integer/null | No | Optional contextual price prediction in invoice currency minor units. |
| `confidence` | number/null | No | Optional model confidence in range `0.0`–`1.0`. |
| `scoredAtUtc` | ISO-8601 timestamp | Yes | UTC scoring time. |
| `correlationId` | string | Yes | Must exactly echo the request value. |

FastAPI should return HTTP 200 for a completed score. MedSync treats all non-success responses, timeouts and invalid/empty bodies as retryable processing failures.

## 6. FastAPI reference shape

This example demonstrates the transport contract, not a production model:

```python
from datetime import datetime, timezone
from enum import Enum
from typing import Any
from uuid import UUID

from fastapi import FastAPI
from pydantic import BaseModel, Field

app = FastAPI(title="MedSync Risk Scoring", version="1.0.0")


class RiskBand(str, Enum):
    low = "Low"
    medium = "Medium"
    high = "High"
    critical = "Critical"


class RiskScoreRequest(BaseModel):
    correlationId: str
    entityType: str
    entityId: UUID
    organizationId: UUID | None = None
    hospitalId: UUID | None = None
    features: dict[str, Any]


class RiskScoreResponse(BaseModel):
    scoreId: str
    riskScore: float = Field(ge=0, le=1)
    riskBand: RiskBand
    modelName: str
    modelVersion: str
    reasonCodes: list[str]
    explanation: str | None = None
    expectedAmountMinor: int | None = None
    confidence: float | None = Field(default=None, ge=0, le=1)
    scoredAtUtc: datetime
    correlationId: str


@app.post("/v1/risk-scores", response_model=RiskScoreResponse)
async def score(request: RiskScoreRequest) -> RiskScoreResponse:
    # First look up an existing result by request.correlationId.
    # Then load approved historical features and call the deployed model.
    score_value = 0.42
    return RiskScoreResponse(
        scoreId=f"example-{request.entityId}",
        riskScore=score_value,
        riskBand=RiskBand.low,
        modelName="example-only",
        modelVersion="0.0.0",
        reasonCodes=["EXAMPLE_RESPONSE"],
        explanation="Example transport implementation; not a trained model.",
        scoredAtUtc=datetime.now(timezone.utc),
        correlationId=request.correlationId,
    )
```

Recommended additional service endpoints are:

- `GET /health/live` for process liveness;
- `GET /health/ready` for model/artifact readiness;
- `GET /metadata` for active model name, version, feature-schema version and training-data cutoff.

These endpoints are recommendations and are not currently called by the .NET API.

## 7. Outbox delivery and retries

`OutboxRiskWorker` runs every five seconds and selects up to 20 `RiskScoreRequested` messages where:

- status is `Pending`;
- `AvailableAtUtc` is not in the future.

On success it:

1. checks whether the correlation ID has already produced a `RiskAssessment`;
2. stores the returned assessment;
3. creates a `ReviewCase` when the score is at or above `RiskScoring:ReviewThreshold` and no unresolved case exists for the entity;
4. marks the outbox message `Processed`.

On failure it:

1. leaves the message `Pending`;
2. increments `AttemptCount`;
3. stores up to 1,000 characters of the error;
4. schedules exponential retry at approximately 2, 4, 8, 16 seconds and so on, capped at 300 seconds.

There is currently no dead-letter terminal state. Production operations should alert on high attempt counts or old pending messages and define a governed replay/dead-letter procedure.

## 8. Deterministic simulator

`RiskScoring:Mode=Simulator` selects `DeterministicRiskScoringClient`:

- it hashes the correlation/entity identity;
- generates a stable score between approximately 0.12 and 0.95;
- maps the score to the same risk bands used by the HTTP contract;
- returns reason codes beginning with `SIMULATED_`;
- explicitly states that the result is not a fraud verdict or trained output.

The simulator exists for frontend development, workflow demonstrations and integration tests. Its score must not be interpreted as real risk or used as training data.

## 9. Human review

When the configured threshold is met, MedSync creates a new review with a generated `ALT-...` reference. A review moves through `New`, `Assigned`, `Investigating` and `Resolved`. Valid final outcomes are:

- `Cleared`;
- `PolicyViolation`;
- `ConfirmedFraud`;
- `InsufficientEvidence`.

Review evidence keeps deterministic findings and AI assessments separate. The model score, model version and reason codes remain visible as evidence; the review outcome is the authoritative human label.

Government patient evidence is pseudonymous unless a hospital administrator grants that named reviewer access to the case for a maximum of 168 hours. Evidence access is audited.

## 10. Training-data strategy

The current API does not train a model. It creates the data foundation needed for later supervised, anomaly and graph approaches.

### 10.1 Candidate features

- counts and values by provider, cashier, dispenser, hospital, item and diagnosis group;
- price distance from approved reference and peer medians;
- number of exceptions requested/approved by actor pair;
- repeated patient/provider relationships;
- time between prescription, invoice, payment and dispensing;
- billed-versus-dispensed differences and refund frequency;
- complaint frequency and resolution outcomes;
- provider–patient–cashier–pharmacy graph centrality and community features;
- season, geography, facility level and payer context.

### 10.2 Labels

Use reviewed outcomes, not raw rule hits or model alerts. A practical label policy should define which outcomes are positive, negative or excluded:

- positive candidate: `ConfirmedFraud`;
- negative candidate: `Cleared` after sufficient investigation;
- separate policy class: `PolicyViolation`;
- exclude/unknown: `InsufficientEvidence`, unresolved and simulator-generated cases.

Prevent label leakage by ensuring features use only information available at the scoring timestamp.

### 10.3 Dataset splitting

Use time-based evaluation and consider hospital-level holdouts. A random row split can place the same actors and relationships in both training and test data, overstating generalization.

For relational collusion models, build graph snapshots as of each scoring time and ensure later investigation outcomes are not included as input features.

## 11. Model evaluation

Fraud is imbalanced, so accuracy alone is misleading. Track:

- precision and recall at the actual review threshold;
- precision among the top N cases that investigators can process;
- area under the precision–recall curve;
- false-positive rate by hospital, geography, payer and provider group;
- calibration of predicted scores;
- median time to confirmed outcome;
- investigator acceptance and reason-code usefulness;
- financial value recovered or prevented after review;
- drift in feature distributions and alert volume.

Evaluate model results separately from deterministic rule performance.

## 12. Security and privacy requirements

For production HTTP mode:

- place the scorer on a private network rather than exposing it publicly;
- use mutual TLS or workload identity/service credentials;
- authenticate MedSync requests and authorize only the scoring endpoint;
- encrypt traffic and data at rest;
- prohibit feature and response bodies from ordinary application logs;
- retain correlation IDs, model metadata and timing for audit;
- validate request sizes and accepted entity types;
- pin and verify model artifacts;
- document data residency and subprocessors;
- apply the same incident response and access-review standards as the healthcare API.

The current HTTP contract does not yet add a service-authentication header. That must be added before placing a scorer outside the API's trusted private network.

## 13. Deployment configuration

Use environment variables to enable HTTP mode:

```bash
export RiskScoring__Mode=Http
export RiskScoring__BaseUrl=http://medsync-risk-scoring:8000
export RiskScoring__ReviewThreshold=0.75
```

Restart the API after changing the configuration. Test the FastAPI contract independently before enabling it, then monitor outbox backlog, response latency, status codes, invalid responses and review-case volume.

## 14. Compatibility checklist

A scoring-service release is compatible when it:

- accepts camel-case JSON at `POST /v1/risk-scores`;
- accepts nullable organization/hospital IDs;
- accepts unknown/additional feature keys without failing;
- returns risk bands as the documented strings;
- returns the same correlation ID;
- keeps `riskScore` and optional `confidence` within `0`–`1`;
- returns UTC timestamps;
- uses stable model/reason identifiers;
- handles correlation IDs idempotently;
- completes within the configured timeout or fails cleanly for retry.

## 15. Related documentation

- [Platform overview](platform-overview.md)
- [Backend architecture](backend.md)
- [Integration guide](integration-guide.md)
