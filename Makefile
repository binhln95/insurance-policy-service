# Shortcuts for the local Docker stack. Run `make` or `make help` to list them.
# Read the same .env as docker compose, when there is one.
-include .env
export

COMPOSE := docker compose
DB_USER ?= $(or $(POSTGRES_USER),postgres)
DB_NAME ?= $(or $(POSTGRES_DB),policy)
LOCALSTACK := insurance-policy-localstack
GATEWAY_DIR ?= ../insurance-graphql-gateway

.DEFAULT_GOAL := help
.PHONY: help env network up up-e2e deps run down restart rebuild logs logs-db logs-aws ps psql queues reset-db clean test migration gateway-sync

help: ## List the commands
	@grep -E '^[a-zA-Z0-9_-]+:.*?## ' $(MAKEFILE_LIST) | awk 'BEGIN {FS = ":.*?## "}; {printf "  \033[36m%-13s\033[0m %s\n", $$1, $$2}'

env: ## Create .env from .env.example (keeps an existing .env)
	@test -f .env && echo ".env already exists" || (cp .env.example .env && echo "created .env")

network: ## Create the shared docker network used with the GraphQL gateway (once)
	@docker network inspect insurance-platform >/dev/null 2>&1 || docker network create insurance-platform

up: network ## Build and start API + database + LocalStack in the background
	$(COMPOSE) up -d --build
	@echo "API: http://localhost:$${POLICY_API_PORT:-5005}/graphql   DB: localhost:$${POLICY_DB_PORT:-15436}   SNS/SQS: localhost:$${LOCALSTACK_PORT:-4568}"

up-e2e: network ## API + database on Quotation's LocalStack (start insurance-quotation-service first with `make up`)
	@docker inspect insurance-quotation-localstack >/dev/null 2>&1 || (echo "Start insurance-quotation-service first (make up there)." && exit 1)
	$(COMPOSE) up -d --build policy-db
	MESSAGING_SERVICE_URL=http://host.docker.internal:4566 $(COMPOSE) up -d --build --no-deps policy-api
	@echo "API: http://localhost:$${POLICY_API_PORT:-5005}/graphql, consuming Quotation's ApplicationApproved on its LocalStack (:4566)"

deps: network ## Start only the database and LocalStack (then F5 / make run)
	$(COMPOSE) up -d policy-db localstack

run: deps ## Run the API from source against the compose database and LocalStack
	DOTNET_ROLL_FORWARD=Major dotnet run --project src/PolicyService.Api

down: ## Stop and remove the containers (data is kept)
	$(COMPOSE) down

restart: ## Restart the API container (no rebuild)
	$(COMPOSE) restart policy-api

rebuild: ## Rebuild the API image from scratch and restart it
	$(COMPOSE) build --no-cache policy-api
	$(COMPOSE) up -d policy-api

logs: ## Follow the API logs
	$(COMPOSE) logs -f policy-api

logs-db: ## Follow the database logs
	$(COMPOSE) logs -f policy-db

logs-aws: ## Follow the LocalStack logs
	$(COMPOSE) logs -f localstack

ps: ## Show container status and health
	$(COMPOSE) ps

psql: ## Open psql in the database container
	$(COMPOSE) exec policy-db psql -U $(DB_USER) -d $(DB_NAME)

queues: ## Show the LocalStack queues and how many messages each holds
	@for q in policy-inbox policy-inbox-dlq payment-inbox; do \
	  printf "%-20s " $$q; \
	  docker exec $(LOCALSTACK) awslocal sqs get-queue-attributes --region ap-southeast-1 \
	    --queue-url http://localhost:4566/000000000000/insurance-local-$$q \
	    --attribute-names ApproximateNumberOfMessages --query Attributes.ApproximateNumberOfMessages --output text; \
	done

reset-db: ## DELETE all local policy data, then start fresh (migrations re-run)
	@read -p "Delete all local policy data? [y/N] " ans && [ "$$ans" = "y" ]
	$(COMPOSE) down -v
	$(COMPOSE) up -d --build

clean: ## Stop everything and delete the volume and the local image
	$(COMPOSE) down -v --rmi local

test: ## Run unit + integration tests (Docker must be running)
	DOTNET_ROLL_FORWARD=Major dotnet test

migration: ## Add an EF Core migration: make migration NAME=AddSomething
	ASPNETCORE_ENVIRONMENT=Development DOTNET_ROLL_FORWARD=Major dotnet ef migrations add $(NAME) -p src/PolicyService.Infrastructure -s src/PolicyService.Api -o Persistence/Migrations

gateway-sync: ## Snapshot this running API's schema into the gateway and recompose the supergraph
	$(MAKE) -C $(GATEWAY_DIR) introspect-policy compose
