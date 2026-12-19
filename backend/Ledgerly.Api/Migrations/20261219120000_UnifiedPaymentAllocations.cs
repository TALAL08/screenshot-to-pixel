using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ledgerly.Api.Migrations
{
    /// <summary>
    /// Unifies payments: money taken on sales/purchase orders or recorded on a document (previously
    /// DocumentPayments, invisible to Payment Records) becomes ordinary Payment rows bound to that
    /// document, and every payment is applied to documents through PaymentAllocations.
    /// Existing rows are copied, never discarded. Payments entered on Payment Records before this
    /// migration have no allocations yet; `--migrate` (or `--reallocate`) applies them FIFO.
    /// </summary>
    public partial class UnifiedPaymentAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Payments on walk-in sales have no customer.
            migrationBuilder.DropForeignKey(name: "FK_Payments_Parties_PartyId", table: "Payments");
            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "Payments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Payments",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "Payments",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<Guid>(
                name: "SourceDocumentId",
                table: "Payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_SourceDocumentId",
                table: "Payments",
                column: "SourceDocumentId",
                unique: true,
                filter: "\"Source\" = 'Order' AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_DocumentId",
                table: "PaymentAllocations",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentId_DocumentId",
                table: "PaymentAllocations",
                columns: new[] { "PaymentId", "DocumentId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_Documents_SourceDocumentId",
                table: "Payments",
                column: "SourceDocumentId",
                principalTable: "Documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_Parties_PartyId",
                table: "Payments",
                column: "PartyId",
                principalTable: "Parties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // 1. Document payments become Payment rows bound to their document (same Id, so they stay
            //    traceable). The first live payment dated on the document date is treated as the order's
            //    "amount received"; the rest as payments recorded on the document later. A payment on a
            //    deleted document stays deleted, matching how balances already ignored it.
            migrationBuilder.Sql("""
                WITH src AS (
                    SELECT dp."Id", dp."DocumentId", dp."PaymentDate", dp."Method", dp."Amount",
                           COALESCE(dp."DeletedAt", d."DeletedAt") AS "DeletedAt",
                           d."PartyId", d."Date" AS "DocDate",
                           ROW_NUMBER() OVER (PARTITION BY dp."DocumentId", (dp."DeletedAt" IS NULL AND d."DeletedAt" IS NULL)
                                              ORDER BY dp."PaymentDate", dp."Id") AS rn,
                           ROW_NUMBER() OVER (ORDER BY dp."PaymentDate", dp."Id") AS seq
                    FROM "DocumentPayments" dp
                    JOIN "Documents" d ON d."Id" = dp."DocumentId"
                )
                INSERT INTO "Payments" ("Id", "Reference", "PartyId", "PaymentDate", "Method", "Amount", "DeletedAt", "CreatedAt", "Source", "SourceDocumentId")
                SELECT "Id", 'PAY-' || replace("Id"::text, '-', ''), "PartyId", "PaymentDate", "Method", "Amount", "DeletedAt",
                       now() + seq * interval '1 microsecond',
                       CASE WHEN "DeletedAt" IS NULL AND rn = 1 AND "PaymentDate" = "DocDate" THEN 'Order' ELSE 'Invoice' END,
                       "DocumentId"
                FROM src;

                INSERT INTO "PaymentAllocations" ("Id", "PaymentId", "DocumentId", "Amount", "CreatedAt", "DeletedAt")
                SELECT gen_random_uuid(), dp."Id", dp."DocumentId", dp."Amount", now(), COALESCE(dp."DeletedAt", d."DeletedAt")
                FROM "DocumentPayments" dp
                JOIN "Documents" d ON d."Id" = dp."DocumentId";
                """);

            // 2. The legacy Documents.PaidAmount column (unused by current code, normally 0) is folded in too.
            migrationBuilder.Sql("""
                CREATE TEMP TABLE legacy_paid AS
                SELECT gen_random_uuid() AS "PaymentId", d."Id" AS "DocumentId", d."PartyId", d."Date", d."PaymentMethod", d."PaidAmount", d."DeletedAt",
                       NOT EXISTS (SELECT 1 FROM "Payments" p WHERE p."SourceDocumentId" = d."Id" AND p."Source" = 'Order' AND p."DeletedAt" IS NULL) AS "CanBeOrder"
                FROM "Documents" d
                WHERE d."PaidAmount" > 0;

                INSERT INTO "Payments" ("Id", "Reference", "PartyId", "PaymentDate", "Method", "Amount", "DeletedAt", "CreatedAt", "Source", "SourceDocumentId")
                SELECT "PaymentId", 'PAY-' || replace("PaymentId"::text, '-', ''), "PartyId", "Date", "PaymentMethod", "PaidAmount", "DeletedAt", now(),
                       CASE WHEN "CanBeOrder" AND "DeletedAt" IS NULL THEN 'Order' ELSE 'Invoice' END, "DocumentId"
                FROM legacy_paid;

                INSERT INTO "PaymentAllocations" ("Id", "PaymentId", "DocumentId", "Amount", "CreatedAt", "DeletedAt")
                SELECT gen_random_uuid(), "PaymentId", "DocumentId", "PaidAmount", now(), "DeletedAt"
                FROM legacy_paid;

                UPDATE "Documents" SET "PaidAmount" = 0 WHERE "PaidAmount" > 0;
                DROP TABLE legacy_paid;
                """);

            migrationBuilder.DropTable(name: "DocumentPayments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocumentPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentPayments_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentPayments_DocumentId",
                table: "DocumentPayments",
                column: "DocumentId");

            // Document-bound payments go back to DocumentPayments; Payment Records keeps only its own.
            migrationBuilder.Sql("""
                INSERT INTO "DocumentPayments" ("Id", "DocumentId", "PaymentDate", "Method", "Amount", "DeletedAt")
                SELECT "Id", "SourceDocumentId", "PaymentDate", "Method", "Amount", "DeletedAt"
                FROM "Payments"
                WHERE "Source" <> 'Manual' AND "SourceDocumentId" IS NOT NULL;

                DELETE FROM "PaymentAllocations";
                DELETE FROM "Payments" WHERE ("Source" <> 'Manual' AND "SourceDocumentId" IS NOT NULL) OR "PartyId" IS NULL;
                """);

            migrationBuilder.DropForeignKey(name: "FK_Payments_Documents_SourceDocumentId", table: "Payments");
            migrationBuilder.DropForeignKey(name: "FK_Payments_Parties_PartyId", table: "Payments");

            migrationBuilder.DropTable(name: "PaymentAllocations");

            migrationBuilder.DropIndex(name: "IX_Payments_SourceDocumentId", table: "Payments");
            migrationBuilder.DropColumn(name: "CreatedAt", table: "Payments");
            migrationBuilder.DropColumn(name: "Source", table: "Payments");
            migrationBuilder.DropColumn(name: "SourceDocumentId", table: "Payments");

            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "Payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_Parties_PartyId",
                table: "Payments",
                column: "PartyId",
                principalTable: "Parties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
