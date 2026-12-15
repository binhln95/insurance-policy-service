#!/usr/bin/env bash
# Publishes an integration event to a LocalStack SNS topic, as Quotation or Payment would, to drive the Policy consumer.
#
#   scripts/publish-event.sh <producer> <eventType> '<data json>' [tenantId]
#
#   scripts/publish-event.sh quotation ApplicationApproved \
#     '{"applicationId":"<uuid>","applicationNumber":"APP-1","quotationId":"<uuid>","customerId":"<uuid>","productId":"<uuid>",
#       "coverageCodes":["HOSPITAL"],"coverageStartDate":"2027-01-01","coverageEndDate":"2027-12-31","totalPremium":1200,
#       "currency":"SGD","paymentFrequency":"ANNUAL","underwritingReference":"<uuid>"}'
#   scripts/publish-event.sh payment PaymentConfirmed '{"policyId":"<uuid>","paymentId":"PAY-1","amount":1200,"currency":"SGD"}'
set -euo pipefail

producer="${1:?producer: quotation | payment}"
event_type="${2:?eventType, e.g. ApplicationApproved}"
data="${3:?data JSON}"
tenant="${4:-00000000-0000-0000-0000-00000000d001}"
region="${AWS_REGION:-ap-southeast-1}"
container="${LOCALSTACK_CONTAINER:-insurance-policy-localstack}"

event_id=$(uuidgen | tr '[:upper:]' '[:lower:]')
now=$(date -u +%Y-%m-%dT%H:%M:%SZ)
envelope=$(cat <<JSON
{"eventId":"${event_id}","eventType":"${event_type}","schemaVersion":1,"occurredAt":"${now}","source":"${producer}","tenantId":"${tenant}","correlationId":"${event_id}","data":${data}}
JSON
)

docker exec "$container" awslocal sns publish --region "$region" \
  --topic-arn "arn:aws:sns:${region}:000000000000:insurance-local-${producer}-events" \
  --message "$envelope" \
  --message-attributes "{\"eventType\":{\"DataType\":\"String\",\"StringValue\":\"${event_type}\"}}"
echo "published ${event_type} (${event_id})"
