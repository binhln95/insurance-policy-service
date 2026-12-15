#!/bin/bash
# LocalStack "ready" hook: creates the SNS topics and SQS queues the Policy service uses, mirroring what the CDK stacks
# create on AWS (insurance-platform-infrastructure: PolicyStack).
#
#   Topics:  insurance-local-{policy,quotation,payment}-events
#   Inbox:   insurance-local-policy-inbox  <- quotation topic (ApplicationApproved) + payment topic (PaymentConfirmed), raw delivery
#            insurance-local-policy-inbox-dlq  (after 5 failed receives)
#   Observer (to see what Policy publishes, as Payment would):
#            insurance-local-payment-inbox <- policy topic (all events)
#
# The names match insurance-quotation-service's LocalStack, so `make up-e2e` can use that one instead.
set -euo pipefail

REGION="${AWS_DEFAULT_REGION:-ap-southeast-1}"
ACCOUNT=000000000000
PREFIX=insurance-local

topic_arn() { echo "arn:aws:sns:${REGION}:${ACCOUNT}:${PREFIX}-$1-events"; }
queue_arn() { echo "arn:aws:sqs:${REGION}:${ACCOUNT}:$1"; }

for producer in policy quotation payment; do
  awslocal sns create-topic --region "$REGION" --name "${PREFIX}-${producer}-events" >/dev/null
done

create_queue() { # name [dlq-name]
  local attrs='{"VisibilityTimeout":"60","ReceiveMessageWaitTimeSeconds":"20"}'
  if [ -n "${2:-}" ]; then
    awslocal sqs create-queue --region "$REGION" --queue-name "$2" >/dev/null
    attrs=$(printf '{"VisibilityTimeout":"60","ReceiveMessageWaitTimeSeconds":"20","RedrivePolicy":"{\\"deadLetterTargetArn\\":\\"%s\\",\\"maxReceiveCount\\":\\"5\\"}"}' "$(queue_arn "$2")")
  fi
  awslocal sqs create-queue --region "$REGION" --queue-name "$1" --attributes "$attrs" >/dev/null
}

subscribe() { # topic-producer queue [filter-json]
  local attributes='{"RawMessageDelivery":"true"}'
  if [ -n "${3:-}" ]; then
    attributes="{\"RawMessageDelivery\":\"true\",\"FilterPolicy\":$(printf '%s' "$3" | python3 -c 'import json,sys;print(json.dumps(sys.stdin.read()))')}"
  fi
  awslocal sns subscribe --region "$REGION" \
    --topic-arn "$(topic_arn "$1")" \
    --protocol sqs \
    --notification-endpoint "$(queue_arn "$2")" \
    --attributes "$attributes" >/dev/null
}

# Policy's inbox: only the events it handles.
create_queue "${PREFIX}-policy-inbox" "${PREFIX}-policy-inbox-dlq"
subscribe quotation "${PREFIX}-policy-inbox" '{"eventType":["ApplicationApproved"]}'
subscribe payment "${PREFIX}-policy-inbox" '{"eventType":["PaymentConfirmed"]}'

# What Payment (and other consumers) would receive from Policy.
create_queue "${PREFIX}-payment-inbox"
subscribe policy "${PREFIX}-payment-inbox"

echo "policy messaging ready: topics + queues created in ${REGION}"
