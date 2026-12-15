# Insurance Policy Service – Business Domain Analysis

**Repository:** `insurance-policy-service`  
**Document Type:** Business Requirements & Architecture Baseline  
**Status:** Proposed  
**Platform:** Insurance Platform

---

## 1. Business Overview

### 1.1. Business Purpose

`insurance-policy-service` is responsible for managing the lifecycle of insurance policies.

A Policy represents an insurance contract issued by the insurer to a policyholder.

After a customer journey has progressed through quotation, application submission, and underwriting approval, Policy Service manages policy issuance and the subsequent lifecycle of the contract.

### 1.2. Responsibilities

- Issue a new insurance policy.
- Activate a policy when activation conditions are satisfied.
- Manage policy status and lifecycle transitions.
- Cancel, suspend, and reinstate policies.
- Manage policy endorsements.
- Manage policy renewals.
- Maintain policy history and audit information.
- Maintain policy document metadata and references.
- Publish policy lifecycle events for downstream services.

### 1.3. Service Boundaries

| Domain | Owner | Policy Service Responsibility |
|---|---|---|
| Customer | Customer Service | Store customer references and snapshots |
| Insurance Product | Product Service | Store product references and snapshots |
| Quotation | Quotation Service | Consume quotation/application information |
| Underwriting | Underwriting Service | Consume underwriting decisions |
| Policy | Policy Service | Own policy lifecycle |
| Payment | Payment Service | Consume payment outcomes |
| Claims | Claims Service | Provide policy information to claims workflows |

Policy Service must not become the owner of customer profiles, product configuration, underwriting rules, or financial transactions.

### 1.4. Historical Snapshot Principle

At issuance, Policy Service should persist relevant contractual information as a snapshot:

- Policyholder and insured-party details.
- Product name and version.
- Selected coverage details.
- Premium amount and currency.
- Coverage limits and exclusions.
- Policy period and contractual terms.

A historical policy must remain interpretable even if Customer Service or Product Service later changes its current data.

---

## 2. Position in the Insurance Journey

A typical insurance purchase journey:

1. **Customer Service:** Maintains customer records.
2. **Product Service:** Defines insurance products, coverages, eligibility and product rules.
3. **Quotation Service:** Prepares quotations and captures customer applications.
4. **Underwriting Service:** Assesses risk and makes underwriting decisions.
5. **Policy Service:** Issues and manages insurance contracts.
6. **Payment Service:** Collects premiums and manages payment transactions.
7. **Claims Service:** Handles claims against eligible policies.

The exact order of payment and activation is product-specific.

Some products require payment before activation; others may allow policy issuance or activation before payment is completed.

This must be represented through business rules rather than hardcoded as one universal workflow.

---

## 3. Policy Issuance Workflow

### 3.1. Main Flow

1. Receive an approved application or issuance command.
2. Validate the source application and underwriting decision.
3. Verify that the application has not already produced a policy.
4. Validate customer, product, insured-party, coverage, premium and policy-period data.
5. Generate a unique policy number.
6. Create the policy and contractual snapshots.
7. Determine the initial policy status.
8. Persist policy, history and outbox event in one local database transaction.
9. Publish `PolicyIssued` through the outbox mechanism.

### 3.2. Issuance Eligibility

Before issuing a policy, validate:

- Application exists and is eligible.
- Underwriting decision is approved.
- Application has not already been issued.
- Product/version is valid.
- Required policyholder and insured-party information is available.
- Premium and currency are known.
- Coverage selections are valid.
- Effective date and expiration date are valid.
- Mandatory pre-issuance payment conditions are satisfied, if applicable.

Do not trust an incoming event payload without validating its identity, provenance and business state.

### 3.3. Idempotency

Issuance must be idempotent.

Duplicate events or retries must not create duplicate policies.

Recommended safeguards:

- Unique constraint on source application ID.
- Idempotency key for externally initiated commands.
- Inbox/processed-message record for consumed events.
- Database transaction covering policy, history and outbox creation.

---

## 4. Core Business Concepts

### 4.1. Policy

The central business concept and Aggregate Root of this service.

| Attribute | Description |
|---|---|
| Id | Internal policy identifier |
| PolicyNumber | Unique policy number |
| CustomerId | Policyholder reference |
| ProductId | Product reference |
| ApplicationId | Source application |
| QuotationId | Source quotation |
| Status | Current policy status |
| EffectiveDate | Coverage start date |
| ExpirationDate | Coverage end date |
| IssuedAt | Issuance timestamp |
| PremiumAmount | Contractual premium |
| Currency | Currency code |
| Version | Optimistic concurrency version |
| CreatedAt | Creation timestamp |
| UpdatedAt | Last update timestamp |

### 4.2. Policyholder

The person or organization that owns the policy and is contractually responsible for it.

The policyholder is not necessarily the insured person or beneficiary.

### 4.3. Insured Party

A person or organization covered by the policy.

A policy may cover one or multiple insured parties depending on the product.

Example: A family health insurance policy may cover several family members.

### 4.4. Beneficiary

A person or entity entitled to receive specified policy benefits when contractual conditions are met.

A policy may have multiple beneficiaries.

Allocation percentages must comply with product and jurisdictional rules.

### 4.5. Policy Coverage

A contractual coverage included in the policy.

Example:

| Coverage | Sum Insured |
|---|---:|
| Hospitalization | 100,000 USD |
| Outpatient | 10,000 USD |
| Dental | 2,000 USD |
| Maternity | 5,000 USD |

These figures are illustrative only.

Coverage information should be snapshotted at issuance.

### 4.6. Policy Endorsement

An endorsement is a controlled change to an already-issued policy.

Examples:

- Change policyholder contact or address details.
- Change beneficiary details.
- Add or remove insured parties.
- Change coverage or sum insured.
- Adjust premium.
- Correct contractual information.

An endorsement should record:

- EndorsementNumber
- PolicyId
- EndorsementType
- EffectiveDate
- Status
- Reason
- PreviousValues
- NewValues
- CreatedAt
- ApprovedAt

Do not silently overwrite material contractual information.

### 4.7. Policy Renewal

Renewal is the process of continuing insurance coverage for a subsequent policy period.

Renewal may require:

- Eligibility checks.
- Premium recalculation.
- Re-underwriting.
- Coverage changes.
- Customer acceptance.
- Payment confirmation.

A renewal should preserve the relationship with the previous policy.

The proposed baseline uses a new policy linked to the previous policy.

---

## 5. Policy Lifecycle and Status Model

### 5.1. Proposed Statuses

| Status | Description |
|---|---|
| PendingIssuance | Issuance has started but is incomplete |
| PendingPayment | Issued but awaiting required payment |
| PendingActivation | Awaiting activation conditions |
| Active | Coverage is currently in force |
| Suspended | Temporarily suspended |
| Lapsed | Coverage has lapsed |
| Cancelled | Policy has been cancelled |
| Expired | Policy term has ended |
| Rejected | Issuance was rejected |

Not every product needs every status.

The status model should be tailored to product rules.

### 5.2. Status Transitions

| From | To | Trigger |
|---|---|---|
| PendingIssuance | PendingPayment | Issuance completed; payment required |
| PendingIssuance | PendingActivation | Issuance completed |
| PendingPayment | Active | Required payment confirmed |
| PendingActivation | Active | Activation conditions satisfied |
| Active | Suspended | Authorized suspension |
| Suspended | Active | Reinstatement approved |
| Suspended | Lapsed | Contractual lapse conditions met |
| Active | Cancelled | Cancellation approved |
| Active | Expired | Policy term ends |
| Active | Lapsed | Contractual lapse conditions met |

### 5.3. Business Invariants

1. A cancelled or expired policy cannot be activated through the normal activation flow.
2. An application must not produce duplicate policies when one-policy-per-application is the business rule.
3. Material policy changes must use the endorsement process.
4. Cancellation requires a reason and effective date.
5. Reinstatement must validate applicable product rules.
6. An expired policy must not automatically return to Active.

Define whether status changes happen immediately or at a future effective date.

---

## 6. Core Business Use Cases

### 6.1. Issue Policy

Input:

- ApplicationId
- UnderwritingDecisionId
- EffectiveDate
- ExpirationDate
- Issuance metadata

Process:

1. Validate application.
2. Validate underwriting approval.
3. Validate issuance eligibility.
4. Check idempotency.
5. Generate PolicyNumber.
6. Create Policy.
7. Create insured parties.
8. Create beneficiaries.
9. Create policy coverages.
10. Record policy history.
11. Persist policy and outbox event atomically.

Output:

- PolicyId
- PolicyNumber
- PolicyStatus

### 6.2. Get and Search Policies

Support retrieval by:

- PolicyId
- PolicyNumber
- CustomerId
- ProductId
- Status
- EffectiveDate
- ExpirationDate

Support pagination, filtering and authorization checks.

### 6.3. Activate Policy

Validate:

- Current status permits activation.
- Required payment conditions are satisfied.
- Effective date is valid.
- No cancellation or expiry restriction prevents activation.

### 6.4. Cancel Policy

Input:

- PolicyId
- CancellationReason
- EffectiveDate
- RequestedBy

Cancellation and refund are separate business operations.

Policy Service owns contractual cancellation.

Payment Service owns refund transactions.

Policy Service may publish an event that causes Payment Service to evaluate and process a refund.

### 6.5. Endorse Policy

Workflow:

1. Create endorsement request.
2. Validate requested changes.
3. Determine whether approval is required.
4. Approve or reject request.
5. Apply approved changes at the effective date.
6. Record endorsement and policy history.
7. Publish relevant event.

### 6.6. Renew Policy

Workflow:

1. Identify policies approaching expiration.
2. Check renewal eligibility.
3. Request premium recalculation.
4. Perform re-underwriting if required.
5. Create renewal offer.
6. Obtain customer acceptance.
7. Satisfy payment conditions.
8. Issue renewal policy.
9. Link new policy to previous policy.

### 6.7. Expire Policy

A scheduled worker identifies policies whose coverage period has ended.

It transitions them according to contractual rules.

Use a consistent business timezone and define whether expiration occurs at the beginning or end of the expiration date.

Jobs must be safe to retry.

---

## 7. Domain Model and Aggregate Design

### 7.1. Policy Aggregate

`Policy` is the proposed Aggregate Root.

Potential entities/value objects owned by the aggregate:

- Policyholder snapshot.
- Insured-party snapshots.
- Beneficiary records.
- Policy coverages.
- Policy period.
- Premium and currency.
- Policy status.

The aggregate should enforce invariants such as:

- Effective date precedes expiration date.
- Beneficiary allocations satisfy applicable rules.
- Coverage selections are valid.
- Invalid lifecycle transitions are rejected.
- Material changes are not applied outside endorsement.

### 7.2. Separate Aggregates

`PolicyEndorsement` and `PolicyRenewal` are candidates for separate aggregates because they have their own lifecycle, approval process and transaction boundaries.

Do not put every related record into one large aggregate.

### 7.3. Suggested Domain Types

**Entities**

- Policy
- PolicyEndorsement
- PolicyRenewal

**Value Objects**

- PolicyId
- PolicyNumber
- Money
- Premium
- PolicyPeriod
- CoverageLimit
- Percentage
- PolicyStatus
- CancellationReason

---

## 8. Database Design

Recommended database: PostgreSQL.

### 8.1. policies

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| policy_number | VARCHAR(50) | Unique policy number |
| customer_id | UUID | Policyholder reference |
| product_id | UUID | Product reference |
| application_id | UUID | Source application |
| quotation_id | UUID | Source quotation |
| status | VARCHAR(30) | Policy status |
| effective_date | DATE | Coverage start |
| expiration_date | DATE | Coverage end |
| issued_at | TIMESTAMPTZ | Issuance timestamp |
| premium_amount | NUMERIC(18,2) | Premium |
| currency | VARCHAR(3) | Currency |
| previous_policy_id | UUID | Previous policy |
| version | BIGINT | Concurrency token |
| created_at | TIMESTAMPTZ | Creation timestamp |
| updated_at | TIMESTAMPTZ | Update timestamp |

Recommended constraints:

- Unique index on policy_number.
- Unique index on application_id if one application produces one policy.
- Indexes on customer_id, status and policy period.

Cross-service IDs are references, not cross-database foreign keys.

### 8.2. policy_insured_parties

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| policy_id | UUID | Policy reference |
| customer_id | UUID nullable | Customer reference |
| full_name | VARCHAR(255) | Insured name snapshot |
| date_of_birth | DATE | Date of birth |
| gender | VARCHAR(20) | Gender |
| identification_number | VARCHAR(100) | Identification |
| relationship | VARCHAR(50) | Relationship |
| created_at | TIMESTAMPTZ | Creation timestamp |

### 8.3. policy_beneficiaries

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| policy_id | UUID | Policy reference |
| full_name | VARCHAR(255) | Beneficiary name |
| relationship | VARCHAR(50) | Relationship |
| identification_number | VARCHAR(100) | Identification |
| allocation_percentage | NUMERIC(5,2) | Allocation |
| created_at | TIMESTAMPTZ | Creation timestamp |

### 8.4. policy_coverages

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| policy_id | UUID | Policy reference |
| coverage_code | VARCHAR(50) | Coverage identifier |
| coverage_name | VARCHAR(255) | Coverage name snapshot |
| sum_insured | NUMERIC(18,2) | Coverage limit |
| currency | VARCHAR(3) | Currency |
| premium_amount | NUMERIC(18,2) | Coverage premium |
| created_at | TIMESTAMPTZ | Creation timestamp |

### 8.5. policy_endorsements

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| endorsement_number | VARCHAR(50) | Unique number |
| policy_id | UUID | Policy reference |
| endorsement_type | VARCHAR(50) | Type |
| status | VARCHAR(30) | Workflow status |
| reason | TEXT | Reason |
| effective_date | DATE | Effective date |
| changes | JSONB | Change details |
| requested_by | UUID | Requester |
| approved_at | TIMESTAMPTZ | Approval timestamp |
| created_at | TIMESTAMPTZ | Creation timestamp |

### 8.6. policy_history

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| policy_id | UUID | Policy reference |
| action | VARCHAR(100) | Action |
| previous_status | VARCHAR(30) | Previous status |
| new_status | VARCHAR(30) | New status |
| changes | JSONB | Changed fields |
| reason | TEXT | Reason |
| performed_by | UUID | Actor |
| created_at | TIMESTAMPTZ | Timestamp |

History/audit records should be append-only from the application's perspective.

### 8.7. policy_documents

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| policy_id | UUID | Policy reference |
| document_type | VARCHAR(50) | Document type |
| document_version | INT | Document version |
| storage_key | VARCHAR(500) | S3 object key |
| file_name | VARCHAR(255) | File name |
| generated_at | TIMESTAMPTZ | Generation timestamp |
| created_at | TIMESTAMPTZ | Creation timestamp |

Store document binaries in S3. Store metadata and references in PostgreSQL.

### 8.8. Additional Tables

Potential additions:

- policy_renewals
- policy_cancellations
- outbox_messages
- inbox_messages
- idempotency_records

Only introduce tables needed by the agreed MVP.

---

## 9. GraphQL API Design

All services use GraphQL and are exposed through the unified API Gateway.

### 9.1. Queries

| Query | Description |
|---|---|
| policy(id) | Get policy by ID |
| policyByNumber(policyNumber) | Get policy by number |
| policies(filter, pagination) | Search policies |
| policyEndorsements(policyId) | Get endorsement history |
| policyHistory(policyId) | Get policy history |
| policyDocuments(policyId) | Get policy documents |

### 9.2. Mutations

| Mutation | Description |
|---|---|
| issuePolicy(input) | Issue policy |
| activatePolicy(input) | Activate policy |
| cancelPolicy(input) | Cancel policy |
| suspendPolicy(input) | Suspend policy |
| reinstatePolicy(input) | Reinstate policy |
| createEndorsement(input) | Create endorsement |
| approveEndorsement(input) | Approve endorsement |
| rejectEndorsement(input) | Reject endorsement |
| createRenewal(input) | Create renewal |
| approveRenewal(input) | Approve renewal |

Avoid generic mutations that allow arbitrary updates to all policy fields.

Each mutation should represent an explicit business command and enforce its business rules.

---

## 10. Integration with Other Services

### 10.1. Integration Summary

| Service | Communication | Purpose |
|---|---|---|
| Identity Service | JWT/SSO validation | Authentication and authorization |
| Customer Service | API/event | Customer references and snapshots |
| Product Service | API/event | Product and coverage snapshots |
| Quotation Service | Event/API | Application information |
| Underwriting Service | Event/API | Underwriting decision |
| Payment Service | Event | Payment confirmation |
| Notification Service | Event | Customer notifications |
| Document capability | Event/API | Generate policy documents |

Prefer asynchronous integration for business lifecycle notifications.

Use synchronous calls only when an immediate response is genuinely required.

### 10.2. Underwriting Integration

When an application is approved, Underwriting Service can publish:

`UnderwritingApproved` or `ApplicationApproved`.

Policy Service consumes the event, validates the source application and decision, and initiates policy issuance.

The event should carry stable identifiers and correlation metadata.

### 10.3. Payment Integration

When Payment Service confirms a payment:

1. Payment Service publishes a payment outcome event.
2. Policy Service consumes the event.
3. Validate payment reference and relationship to policy.
4. Check activation conditions.
5. Activate policy if eligible.
6. Publish PolicyActivated.

Payment Service owns payment transactions, reconciliation and refunds.

Policy Service owns contractual status transitions.

### 10.4. Customer and Product Integration

Policy Service should not call Customer Service or Product Service for every policy read.

Persist snapshots required to interpret the contract.

Current profile data may be retrieved for non-contractual display purposes, but it must not overwrite historical contractual data.

---

## 11. Domain Events and Messaging

### 11.1. Proposed Events

| Event | Trigger |
|---|---|
| PolicyIssued | Policy issued |
| PolicyActivated | Policy activated |
| PolicyCancelled | Policy cancelled |
| PolicySuspended | Policy suspended |
| PolicyReinstated | Policy reinstated |
| PolicyLapsed | Policy lapsed |
| PolicyExpired | Policy expired |
| PolicyEndorsementCreated | Endorsement created |
| PolicyEndorsementApproved | Endorsement approved |
| PolicyRenewalCreated | Renewal created |
| PolicyRenewed | Renewal completed |

### 11.2. Example: PolicyIssued

```json
{
  "eventId": "uuid",
  "eventType": "PolicyIssued",
  "occurredAt": "2026-12-15T10:00:00Z",
  "correlationId": "uuid",
  "payload": {
    "policyId": "uuid",
    "policyNumber": "POL-2026-000001",
    "customerId": "uuid",
    "productId": "uuid",
    "applicationId": "uuid",
    "status": "PendingPayment",
    "effectiveDate": "2027-01-01",
    "expirationDate": "2027-12-31",
    "premiumAmount": 1200,
    "currency": "USD"
  }
}
```

Example values are illustrative.

### 11.3. Reliability Requirements

- Use Transactional Outbox Pattern.
- Make event consumers idempotent.
- Include a unique EventId.
- Implement retry with backoff.
- Configure Dead Letter Queue.
- Include correlation and causation identifiers.
- Do not assume global message ordering unless explicitly designed.

The platform uses AWS SNS. SNS can fan out messages to SQS queues so each subscribing service has an independently scalable consumer.

Use SQS buffering, retries and DLQs for durable consumption.

---

## 12. Background Jobs

| Job | Frequency | Purpose |
|---|---|---|
| PolicyExpirationJob | Daily or scheduled | Find policies whose term has ended |
| PolicyLapseJob | Daily or scheduled | Process policies meeting lapse conditions |
| PolicyRenewalReminderJob | Daily | Identify policies approaching expiration |
| PolicyActivationJob | Optional | Process scheduled activation |
| PolicyDocumentJob | Event-driven | Generate policy documents |

Jobs must be retry-safe, observable and protected against duplicate processing.

Use an explicit business timezone and well-defined effective-time semantics.

---

## 13. Security and Authorization

Policy information is sensitive and must be protected by authentication, authorization and ownership checks.

| Role | Example Permissions |
|---|---|
| Customer | View policies they are authorized to access |
| Agent | View/manage policies within assigned scope |
| Underwriter | View relevant policy information |
| Policy Administrator | Manage permitted policy operations |
| Policy Manager | Approve controlled policy changes |
| System | Execute authorized background operations |

Security requirements:

1. Customers can access only policies they own or are explicitly authorized to access.
2. Agents are restricted to their assigned scope.
3. Cancellation and endorsement approval require explicit permissions.
4. Material changes must be auditable.
5. Service credentials must never be exposed through GraphQL.
6. Identity Service remains the platform's identity authority.
7. Policy Service enforces authorization using validated identity and permission claims or the agreed authorization integration.

---

## 14. Technical Architecture

The following decisions inherit the platform architecture.

| Component | Technology |
|---|---|
| Language | C# / .NET |
| API | GraphQL |
| GraphQL Framework | HotChocolate |
| Architecture | Clean Architecture |
| Domain Modeling | DDD |
| ORM | Entity Framework Core |
| Database | PostgreSQL |
| Messaging | AWS SNS + SQS |
| Object Storage | AWS S3 |
| Compute | AWS EC2 |
| Infrastructure as Code | AWS CDK |
| Authentication | Identity Service / SSO |

### 14.1. Suggested Repository Structure

```text
insurance-policy-service/
├── src/
│   ├── Insurance.Policy.Api/
│   │   ├── GraphQL/
│   │   │   ├── Queries/
│   │   │   ├── Mutations/
│   │   │   └── Types/
│   │   ├── Middleware/
│   │   └── Program.cs
│   │
│   ├── Insurance.Policy.Application/
│   │   ├── Policies/
│   │   │   ├── Commands/
│   │   │   ├── Queries/
│   │   │   └── Handlers/
│   │   ├── Endorsements/
│   │   ├── Renewals/
│   │   ├── Events/
│   │   └── Interfaces/
│   │
│   ├── Insurance.Policy.Domain/
│   │   ├── Policies/
│   │   │   ├── Entities/
│   │   │   ├── ValueObjects/
│   │   │   ├── Events/
│   │   │   └── Exceptions/
│   │   ├── Endorsements/
│   │   ├── Renewals/
│   │   └── Common/
│   │
│   ├── Insurance.Policy.Infrastructure/
│   │   ├── Persistence/
│   │   │   ├── Configurations/
│   │   │   ├── Repositories/
│   │   │   └── Migrations/
│   │   ├── Messaging/
│   │   ├── Storage/
│   │   └── BackgroundJobs/
│   │
│   └── Insurance.Policy.Worker/
│       ├── Consumers/
│       ├── Jobs/
│       └── Program.cs
│
├── tests/
│   ├── Insurance.Policy.UnitTests/
│   ├── Insurance.Policy.IntegrationTests/
│   └── Insurance.Policy.ArchitectureTests/
│
├── deployment/
│   ├── dev.yaml
│   ├── staging.yaml
│   └── production.yaml
│
├── Dockerfile
├── README.md
└── Insurance.Policy.sln
```

API and Worker can share Domain, Application and Infrastructure projects.

Worker should invoke application handlers/services directly rather than calling its own GraphQL API.

---

## 15. Non-functional Requirements

| Requirement | Description |
|---|---|
| Data Consistency | Enforce policy invariants and local transaction consistency |
| Idempotency | Prevent duplicate issuance and duplicate event effects |
| Auditability | Preserve history of material changes |
| Concurrency | Use optimistic concurrency control |
| Reliability | Outbox, retry and DLQ |
| Scalability | Scale API and Worker independently |
| Security | RBAC and ownership checks |
| Traceability | Propagate correlation IDs |
| Data Integrity | Database constraints and domain invariants |

Additional considerations:

- Policy number generation must be safe under concurrent issuance.
- Use EF Core concurrency tokens or an explicit version column.
- Avoid distributed transactions across Policy, Underwriting and Payment.
- Use Saga/Process Manager if issuance requires a long-running multi-service workflow.
- Protect personally identifiable information.

---

## 16. MVP Scope and Delivery Phases

### Phase 1 – Core Policy (MVP)

- Issue Policy.
- Get Policy.
- Search Policies.
- Activate Policy.
- Cancel Policy.
- Policy status management.
- Policy history.
- Underwriting integration.
- Idempotent issuance.
- Outbox event publishing.

### Phase 2 – Policy Management

- Endorsement workflow.
- Policy document integration.
- Suspension.
- Reinstatement.
- Expiration job.

### Phase 3 – Advanced Lifecycle

- Renewal workflow.
- Lapse management.
- Payment integration.
- Automated renewal processing.
- Advanced approval workflow.

Establish a reliable issuance and policy-query foundation before implementing every lifecycle capability.

---

## 17. Key Architecture Decisions

1. **Policy snapshots:** Store contractual snapshots at issuance.
2. **Policy Aggregate Root:** Enforce invariants through the aggregate.
3. **Endorsement as a business process:** Material changes must be recorded, effective-dated and approved when required.
4. **Idempotent issuance:** Duplicate commands and messages must not create duplicate policies.
5. **Separate Payment ownership:** Policy owns the insurance contract; Payment owns financial transactions.
6. **Local transactions and messaging:** Use Outbox to atomically persist policy changes and outgoing events.
7. **Explicit lifecycle rules:** Define transitions and effective-time behavior per product.

---

## 18. Repository Responsibility

| Repository | Type | Purpose |
|---|---|---|
| insurance-platform-architecture | Management | Central architecture and project documentation |
| insurance-platform-infrastructure | Infrastructure | AWS CDK and deployment infrastructure |
| insurance-api-gateway | Gateway | Unified GraphQL API |
| insurance-identity-service | Microservice | Authentication and authorization |
| insurance-customer-service | Microservice | Customer domain |
| insurance-product-service | Microservice | Product domain |
| insurance-quotation-service | Microservice | Quotation and Application domain |
| insurance-underwriting-service | Microservice | Risk assessment and underwriting |
| insurance-policy-service | Microservice | Policy issuance and lifecycle |

---

## 19. Definition of Done

The Policy Service MVP is complete when:

- [ ] It can receive/process an application approved for issuance.
- [ ] It validates the underwriting decision.
- [ ] It can issue a policy.
- [ ] It generates a unique policy number.
- [ ] It prevents duplicate issuance.
- [ ] It stores policyholder, insured-party, beneficiary and coverage snapshots as required.
- [ ] It can retrieve a policy by ID and policy number.
- [ ] It can search policies by customer and status.
- [ ] It can activate an eligible policy.
- [ ] It can cancel a policy with reason and effective date.
- [ ] It records policy history.
- [ ] It publishes PolicyIssued.
- [ ] It consumes the agreed underwriting event or command.
- [ ] It implements Transactional Outbox Pattern.
- [ ] Its message consumers are idempotent.
- [ ] It has unit and integration tests.
- [ ] It includes deployment YAML.
- [ ] Its README documents business scope and technical architecture.

---

## 20. Recommended Next Service

After Policy Service, the recommended next domain is `insurance-payment-service`.
 
This follows naturally because the platform can then manage:

- Premium collection.
- Payment transactions and confirmation.
- Payment schedules for recurring premiums.
- Refunds following eligible cancellations.
- Payment reconciliation.

The boundary remains important:

- Payment Service owns money movement and payment records.
- Policy Service owns policy lifecycle and contractual status.

The two services coordinate through well-defined events and commands.

---

**End of document.**