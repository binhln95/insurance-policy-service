#!/usr/bin/env bash
# Prints (and deletes) the messages waiting in a LocalStack queue, e.g. what Payment would receive from Policy:
#   scripts/read-queue.sh payment-inbox
#   scripts/read-queue.sh policy-inbox-dlq
set -euo pipefail
name="insurance-local-${1:?queue suffix, e.g. payment-inbox}"
region="${AWS_REGION:-ap-southeast-1}"
container="${LOCALSTACK_CONTAINER:-insurance-policy-localstack}"
url="http://localhost:4566/000000000000/${name}"

while :; do
  out=$(docker exec "$container" awslocal sqs receive-message --region "$region" --queue-url "$url" \
    --max-number-of-messages 10 --wait-time-seconds 1 --message-attribute-names All)
  [ -z "$out" ] && break
  echo "$out" | python3 -c 'import json,sys
for m in json.load(sys.stdin).get("Messages",[]):
    print(json.dumps(json.loads(m["Body"]), indent=2))'
  echo "$out" | python3 -c 'import json,sys
for m in json.load(sys.stdin).get("Messages",[]): print(m["ReceiptHandle"])' | while read -r h; do
    docker exec "$container" awslocal sqs delete-message --region "$region" --queue-url "$url" --receipt-handle "$h"
  done
done
