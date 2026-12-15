using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PolicyService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "policy");

            migrationBuilder.CreateSequence(
                name: "endorsement_number_seq",
                schema: "policy");

            migrationBuilder.CreateSequence(
                name: "policy_number_seq",
                schema: "policy");

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "policies",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    application_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    underwriting_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    effective_date = table.Column<DateOnly>(type: "date", nullable: false),
                    expiration_date = table.Column<DateOnly>(type: "date", nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    issued_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    premium_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    payment_frequency = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    payment_required = table.Column<bool>(type: "boolean", nullable: false),
                    payment_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    payment_confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    activated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    suspended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancellation_effective_date = table.Column<DateOnly>(type: "date", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    terminated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    previous_policy_id = table.Column<Guid>(type: "uuid", nullable: true),
                    channel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    policyholder = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policies", x => x.id);
                    table.CheckConstraint("ck_policies_channel", "channel IN ('api', 'event', 'renewal')");
                    table.CheckConstraint("ck_policies_payment_frequency", "payment_frequency IN ('annual', 'semi_annual', 'quarterly', 'monthly')");
                    table.CheckConstraint("ck_policies_period", "effective_date < expiration_date");
                    table.CheckConstraint("ck_policies_premium", "premium_amount > 0");
                    table.CheckConstraint("ck_policies_status", "status IN ('pending_issuance', 'pending_payment', 'pending_activation', 'active', 'suspended', 'lapsed', 'cancelled', 'expired', 'rejected')");
                });

            migrationBuilder.CreateTable(
                name: "policy_endorsements",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endorsement_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endorsement_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    effective_date = table.Column<DateOnly>(type: "date", nullable: false),
                    previous_values = table.Column<string>(type: "jsonb", nullable: false),
                    new_values = table.Column<string>(type: "jsonb", nullable: false),
                    requested_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    requested_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    rejected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    rejection_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_endorsements", x => x.id);
                    table.CheckConstraint("ck_policy_endorsements_endorsement_type", "endorsement_type IN ('policyholder_details_change', 'beneficiary_change', 'insured_party_change', 'coverage_change', 'premium_adjustment', 'correction')");
                    table.CheckConstraint("ck_policy_endorsements_status", "status IN ('pending_approval', 'approved', 'rejected')");
                });

            migrationBuilder.CreateTable(
                name: "policy_renewals",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    effective_date = table.Column<DateOnly>(type: "date", nullable: false),
                    expiration_date = table.Column<DateOnly>(type: "date", nullable: false),
                    premium_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    requested_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    offered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decline_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    renewed_policy_id = table.Column<Guid>(type: "uuid", nullable: true),
                    renewed_policy_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_renewals", x => x.id);
                    table.CheckConstraint("ck_policy_renewals_status", "status IN ('offered', 'completed', 'declined')");
                });

            migrationBuilder.CreateTable(
                name: "policy_beneficiaries",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    relationship = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    identification_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    allocation_percentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_beneficiaries", x => x.id);
                    table.CheckConstraint("ck_policy_beneficiaries_allocation", "allocation_percentage > 0 AND allocation_percentage <= 100");
                    table.ForeignKey(
                        name: "fk_policy_beneficiaries_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "policy",
                        principalTable: "policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "policy_coverages",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    coverage_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    coverage_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    sum_insured = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    premium_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_coverages", x => x.id);
                    table.ForeignKey(
                        name: "fk_policy_coverages_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "policy",
                        principalTable: "policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "policy_documents",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    document_version = table.Column<int>(type: "integer", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    generated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_documents", x => x.id);
                    table.ForeignKey(
                        name: "fk_policy_documents_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "policy",
                        principalTable: "policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "policy_history",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    previous_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    new_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    changes = table.Column<string>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    performed_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_history", x => x.id);
                    table.CheckConstraint("ck_policy_history_new_status", "new_status IN ('pending_issuance', 'pending_payment', 'pending_activation', 'active', 'suspended', 'lapsed', 'cancelled', 'expired', 'rejected')");
                    table.CheckConstraint("ck_policy_history_previous_status", "previous_status IS NULL OR previous_status IN ('pending_issuance', 'pending_payment', 'pending_activation', 'active', 'suspended', 'lapsed', 'cancelled', 'expired', 'rejected')");
                    table.ForeignKey(
                        name: "fk_policy_history_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "policy",
                        principalTable: "policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "policy_insured_parties",
                schema: "policy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    full_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    gender = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    identification_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    relationship = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_insured_parties", x => x.id);
                    table.ForeignKey(
                        name: "fk_policy_insured_parties_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "policy",
                        principalTable: "policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_unprocessed",
                schema: "policy",
                table: "outbox_messages",
                columns: new[] { "occurred_at", "id" },
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_policies_status_period",
                schema: "policy",
                table: "policies",
                columns: new[] { "status", "effective_date", "expiration_date" });

            migrationBuilder.CreateIndex(
                name: "ix_policies_tenant_id_customer_id",
                schema: "policy",
                table: "policies",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_policies_tenant_id_status",
                schema: "policy",
                table: "policies",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_policies_policy_number",
                schema: "policy",
                table: "policies",
                column: "policy_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_policies_tenant_id_application_id",
                schema: "policy",
                table: "policies",
                columns: new[] { "tenant_id", "application_id" },
                unique: true,
                filter: "application_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_policies_tenant_id_idempotency_key",
                schema: "policy",
                table: "policies",
                columns: new[] { "tenant_id", "idempotency_key" },
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_policies_tenant_id_previous_policy_id",
                schema: "policy",
                table: "policies",
                columns: new[] { "tenant_id", "previous_policy_id" },
                unique: true,
                filter: "previous_policy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_policy_beneficiaries_policy_id",
                schema: "policy",
                table: "policy_beneficiaries",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_policy_coverages_policy_id",
                schema: "policy",
                table: "policy_coverages",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ux_policy_documents_policy_id_type_version",
                schema: "policy",
                table: "policy_documents",
                columns: new[] { "policy_id", "document_type", "document_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_policy_endorsements_tenant_id_policy_id",
                schema: "policy",
                table: "policy_endorsements",
                columns: new[] { "tenant_id", "policy_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ux_policy_endorsements_endorsement_number",
                schema: "policy",
                table: "policy_endorsements",
                column: "endorsement_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_policy_endorsements_tenant_id_policy_id_pending",
                schema: "policy",
                table: "policy_endorsements",
                columns: new[] { "tenant_id", "policy_id" },
                unique: true,
                filter: "status = 'pending_approval'");

            migrationBuilder.CreateIndex(
                name: "ix_policy_history_policy_id",
                schema: "policy",
                table: "policy_history",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_policy_insured_parties_policy_id",
                schema: "policy",
                table: "policy_insured_parties",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_policy_renewals_tenant_id_policy_id",
                schema: "policy",
                table: "policy_renewals",
                columns: new[] { "tenant_id", "policy_id", "offered_at" });

            migrationBuilder.CreateIndex(
                name: "ux_policy_renewals_tenant_id_policy_id_open",
                schema: "policy",
                table: "policy_renewals",
                columns: new[] { "tenant_id", "policy_id" },
                unique: true,
                filter: "status IN ('offered', 'completed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_beneficiaries",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_coverages",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_documents",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_endorsements",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_history",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_insured_parties",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policy_renewals",
                schema: "policy");

            migrationBuilder.DropTable(
                name: "policies",
                schema: "policy");

            migrationBuilder.DropSequence(
                name: "endorsement_number_seq",
                schema: "policy");

            migrationBuilder.DropSequence(
                name: "policy_number_seq",
                schema: "policy");
        }
    }
}
