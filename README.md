# insurance-policy-service

Policy administration for the insurance platform: it turns an approved application into an insurance contract and
owns that contract for its whole life — issuance, payment confirmation, activation, suspension/reinstatement,
cancellation, lapse, expiry, endorsements (mid-term changes with four-eyes approval) and renewals. Every change is
kept in an append-only policy history for audit.

Business source: [doc/insurance-customer-service-business-domain.md](doc/insurance-customer-service-business-domain.md).

.NET 8, Clean Architecture (Domain / Application / Infrastructure / Api), CQRS with MediatR, EF Core + PostgreSQL,
Hot Chocolate GraphQL with Apollo Federation (`Policy @key(id)`), transactional outbox → SNS, SQS inbox. Same
conventions as insurance-quotation-service and insurance-underwriting-service.

## Lifecycle

```
                issue                      payment confirmed           effective date reached
 (approved) ──────────► PENDING_PAYMENT ─────────────────► PENDING_ACTIVATION ─────────────────► ACTIVE
                 └─ no payment required ──────────────────────────▲                              │  ▲
                                                                                         suspend │  │ reinstate
 CANCELLED ◄── cancel (from ACTIVE, SUSPENDED, PENDING_*)                                        ▼  │
 EXPIRED   ◄── expiration date passed (ACTIVE)                                              SUSPENDED
 LAPSED    ◄── suspended longer than LapseAfterSuspendedDays (90)  ◄─────────────────────────────┘
```

- **Issuance** — from Quotation's `ApplicationApproved` event (channel `EVENT`), or by the `issuePolicy` mutation
  (channel `API`), which first verifies the decision with Underwriting. One policy per application; idempotency key per tenant.
  Numbers: `POL-YYYY-NNNNNN`, endorsements `END-YYYY-NNNNNN` (PostgreSQL sequences).
- **Payment** — `Policy:Issuance:PaymentRequired` (default `true`), with exceptions per product. `PaymentConfirmed` or
  `activatePolicy(paymentReference)` confirms it.
- **Scheduled transitions** — a background job activates due policies, expires ended ones and lapses long suspensions;
  "today" is the business date in `Policy:BusinessTimeZone` (Asia/Singapore).
- **Endorsements** — one pending per policy; the approver must not be the requester; applied on approval.
- **Renewals** — offered for active/expired policies (default: next day after expiry, same term and premium);
  approval issues a new policy linked by `previousPolicyId`.

## Run locally

Prerequisites: Docker, .NET SDK (see `global.json`).

```bash
make up            # API + PostgreSQL + LocalStack (SNS/SQS); http://localhost:5005/graphql
make logs          # follow the API
make test          # unit + integration tests (Testcontainers, Docker must run)
make gateway-sync  # publish this schema to insurance-graphql-gateway (introspect + compose)
make help          # every command
```

| What | Where |
|---|---|
| GraphQL (Nitro UI) | http://localhost:5005/graphql |
| Health | http://localhost:5005/health, `/health/ready` |
| PostgreSQL | localhost:15436, database `policy`, user/password `postgres` (see `.env.example`) |
| LocalStack | localhost:4568 (topics `policy`, `quotation`, `payment`; queues `policy-inbox` + DLQ, `payment-inbox` observer) |

`make deps` + `make run` (or F5 in VS Code) runs the API from source against the compose database and LocalStack.
`make up-e2e` uses Quotation's LocalStack (port 4566) instead, for end-to-end flows.

Simulate upstream events:

```bash
scripts/publish-event.sh quotation ApplicationApproved '{"applicationId":"…", …}'   # → a policy in PENDING_PAYMENT
scripts/publish-event.sh payment PaymentConfirmed '{"policyId":"…","paymentId":"PAY-1","amount":1200,"currency":"SGD"}'
scripts/read-queue.sh payment-inbox                                                # see PolicyIssued etc.
```

Auth is disabled locally (`Auth__Disabled=true`): every request is a user with all policy permissions.
Headers: `X-Tenant-Id`, `X-User-Id` (act as another user, e.g. to approve an endorsement), `X-Customer-Id` (act as a
customer: only their policies). Set `AUTH_DISABLED=false` to require JWTs from insurance-identity-service.

### Try it

```graphql
mutation {
  issuePolicy(input: {
    applicationId: "0193f6a0-0000-7000-8000-000000000001"
    underwritingDecisionId: "0193f6a0-0000-7000-8000-000000000009"
    customerId: "0193f6a0-0000-7000-8000-000000000002"
    productId:  "0193f6a0-0000-7000-8000-000000000003"
    effectiveDate: "2027-01-01", expirationDate: "2027-12-31"
    premiumAmount: 1200, currency: "SGD", paymentFrequency: MONTHLY
    coverages: [{ coverageCode: "DEATH", sumInsured: 200000 }]
    beneficiaries: [{ fullName: "Jane Doe", relationship: "SPOUSE", allocationPercentage: 100 }]
    idempotencyKey: "demo-1"
  }) { id policyNumber status }
}
```

Locally the Underwriting check calls `http://localhost:5004/graphql`: run insurance-underwriting-service, or issue
through the `ApplicationApproved` event instead.

## API

| Operation | Permission |
|---|---|
| `policy`, `policyByNumber`, `policies`, `policyHistory`, `policyDocuments`, `policyEndorsements`, `policyEndorsement`, `policyRenewals` | `policy:read` (customers see only their own) |
| `issuePolicy`, `approveRenewal` | `policy:issue` |
| `activatePolicy`, `suspendPolicy`, `reinstatePolicy`, `addPolicyDocument` | `policy:update` |
| `cancelPolicy` | `policy:cancel` |
| `createEndorsement` | `policy:endorse` |
| `approveEndorsement`, `rejectEndorsement` | `policy:approve` — **new, add it to Identity's permission catalog** |
| `createRenewal`, `declineRenewal` | `policy:renew` |

## Events

Envelope `{eventId, eventType, schemaVersion, occurredAt, source: "policy", tenantId, correlationId, causationId, data}`.

| Direction | Events |
|---|---|
| Publishes (SNS `insurance-<env>-policy-events`) | `PolicyIssued`, `PolicyPaymentConfirmed`, `PolicyActivated`, `PolicySuspended`, `PolicyReinstated`, `PolicyCancelled`, `PolicyLapsed`, `PolicyExpired`, `PolicyEndorsed`, `PolicyEndorsementCreated/Approved/Rejected`, `PolicyRenewalCreated`, `PolicyRenewed` |
| Consumes (SQS `insurance-<env>-policy-inbox`) | `ApplicationApproved` (source `quotation`), `PaymentConfirmed` (source `payment`, subscribed on AWS once a payment service exists) |

Payloads carry ids, numbers, amounts and dates — no personal data.

## Deploy

CI/CD in `.github/workflows/ci-cd.yml` (build → test → deploy to dev on `main`). See [deploy/DEPLOYMENT.md](deploy/DEPLOYMENT.md).
