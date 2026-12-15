# Deployment guide: insurance-policy-service

How PolicyService.Api is deployed to the dev environment on AWS: an ECS service with one container, on the platform's shared EC2 instance. It is **internal only**: it has no public port, and other containers reach it as `http://policy:8080` through ECS Service Connect. The GraphQL gateway routes the `policy` subgraph there.

The platform (cluster, instance, database, roles, SNS topic, SQS queues) belongs to **insurance-platform-infrastructure**
(stack `Insurance-dev-Policy`). That repository also performs this service's first deployment. This repository
owns its own **task definition** and deploys new versions **on its own**, without touching other services.

```
Internet ─► gateway (public) ─► http://policy:8080/graphql ─► PolicyService.Api ──► http://underwriting:8080/graphql
                                                                 │  │               (issuePolicy: verify the decision)
          SNS insurance-dev-policy-events ◄── outbox publisher ──┤  └──► RDS PostgreSQL, database "policy" (TLS)
          SQS insurance-dev-policy-inbox ──► SQS consumer ───────┘
               ▲ quotation events: ApplicationApproved
               └─ after 5 failed receives ─► insurance-dev-policy-inbox-dlq
```

## 1. How it works

| File | Role |
|---|---|
| `deploy/service.yaml` | Settings that are the same in every environment: name, port, memory, entry point |
| `deploy/environments/dev.yaml` | Settings for `dev`, deep-merged over `service.yaml`: region, cluster, environment variables, secrets |
| `.github/workflows/ci-cd.yml` | The whole pipeline: build, test, then (on `main`) the platform's reusable workflow `deploy-service.yml` |

On a deploy, the platform's `scripts/deploy-service.sh`:

1. merges the two yaml files;
2. renders an ECS task definition from them (family `insurance-dev-policy`);
3. replaces `{{ssm:...}}` with values published by the infrastructure;
4. builds the image for `linux/amd64`, tagged with the commit SHA, and pushes it to ECR `insurance/policy`;
5. updates the ECS service `policy` in cluster `insurance-dev` and waits until it is stable.

It fails if the new version does not become healthy; the ECS circuit breaker then rolls back to the previous version.
Secrets in yaml are **ARNs only**: ECS injects the values when the container starts.

## 2. Prerequisites

- The infrastructure is deployed. Policy subscribes to Quotation's topic (SSM `/insurance/dev/quotation/events-topic-arn`),
  so `Insurance-dev-Quotation` must exist first:
  ```bash
  cd ../insurance-platform-infrastructure
  npx cdk deploy Insurance-dev-Ecr Insurance-dev-GithubOidc Insurance-dev-Policy
  ```
  The Policy stack creates the ECS service (placeholder container), roles, log group, the deploy role
  `insurance-dev-deploy-policy`, the SNS topic, the inbox queue + DLQ and the SSM parameters
  `/insurance/dev/policy/events-topic-arn` and `/insurance/dev/policy/inbox-queue-url`.
- Identity is deployed and running (JWT signing keys), and Underwriting is running (`issuePolicy` checks the decision there).
- Identity's permission catalog grants the policy permissions (see the README). **`policy:approve` is new** and must be added there.
- Optional: repository variable `AWS_ACCOUNT_ID` to deploy to another account. Without it, the dev account `925126087404` is used.

## 3. Deploy

**Automatically:** every push to `main` runs **CI/CD** (`build ──► test ──► Deploy to dev`). Pull requests stop after `test`.

**By hand from GitHub:** Actions → **CI/CD** → Run workflow (on `main`).

**From a workstation** (Docker, `jq`, `yq` v4; `insurance-platform-infrastructure` checked out next to this repository):

```bash
RENDER_ONLY=1 ../insurance-platform-infrastructure/scripts/deploy-service.sh . dev   # preview the task definition
../insurance-platform-infrastructure/scripts/deploy-service.sh . dev                 # deploy (clean working tree)
```

After the first deploy, publish the schema to the gateway: in insurance-graphql-gateway, `make introspect-policy compose`
(or `make gateway-sync` here), commit, and let the gateway deploy.

## 4. Verify

```bash
aws ecs describe-services --cluster insurance-dev --services policy \
  --query "services[0].deployments[0].[taskDefinition,rolloutState,runningCount]" --output table
aws logs tail /insurance/dev/policy --since 10m   # "Outbox publisher started", "SQS consumer listening", lifecycle job

for q in insurance-dev-policy-inbox insurance-dev-policy-inbox-dlq; do
  aws sqs get-queue-attributes --queue-url "$(aws sqs get-queue-url --queue-name $q --query QueueUrl --output text)" \
    --attribute-names ApproximateNumberOfMessages --query Attributes --output text
done
```

## 5. Changing the deployment

| Change | Where |
|---|---|
| Memory | `container.memoryReservationMiB` / `memoryLimitMiB` in `deploy/service.yaml` (the instance is shared) |
| Environment variable | `container.environment` in `deploy/environments/dev.yaml` (e.g. `Policy__Issuance__PaymentRequired`) |
| Consume `PaymentConfirmed` | Once a payment stack exists: add `payment: ['PaymentConfirmed']` to `CONSUMED_EVENTS` in `PolicyStack`; the processor here already handles it |
| GraphQL schema | `make gateway-sync` (runs `make introspect-policy compose` in insurance-graphql-gateway) |

## 6. Notes

- **Database.** The entry point builds `ConnectionStrings__PolicyDb` from `DB_HOST`, `DB_PORT`, `DB_NAME=policy` and the injected `DB_USER` / `DB_PASSWORD`, with `SSL Mode=Require`. Migrations run at startup (schema `policy`, sequences for policy and endorsement numbers).
- **Messaging.** No AWS keys: the SDK uses the task role. Events go through the transactional outbox (`policy.outbox_messages`); consumed events are de-duplicated by `eventId` in `policy.inbox_messages`. Events from an unexpected `source` are rejected.
- **Lifecycle job.** Runs in the API process every `Policy__Lifecycle__IntervalMinutes` (60 by default): activates due policies, expires ended ones, lapses policies suspended longer than `LapseAfterSuspendedDays`. "Today" is computed in `Policy__BusinessTimeZone` (Asia/Singapore).
- **Privacy.** Event payloads carry ids, numbers, amounts and dates only; policyholder, insured and beneficiary details never leave the service.
