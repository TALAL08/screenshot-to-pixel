using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ledgerly.Api.Migrations
{
    /// <inheritdoc />
    public partial class DocumentPaymentsAndSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Walk-in sales keep the party nullable at the database level.
            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "Documents",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.DropForeignKey("FK_Documents_Parties_PartyId", "Documents");

            migrationBuilder.AddForeignKey(
                name: "FK_Documents_Parties_PartyId",
                table: "Documents",
                column: "PartyId",
                principalTable: "Parties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Documents",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "Documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PaidAmount",
                table: "Documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "Documents",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "Cash");

            migrationBuilder.AddColumn<string>(
                name: "WeightNote",
                table: "Documents",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Documents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WeightKg",
                table: "DocumentItem",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("DocumentPayments");

            migrationBuilder.DropColumn("WeightKg", "DocumentItem");
            migrationBuilder.DropColumn("DeletedAt", "Payments");
            migrationBuilder.DropColumn("DeletedAt", "Documents");
            migrationBuilder.DropColumn("WeightNote", "Documents");
            migrationBuilder.DropColumn("PaymentMethod", "Documents");
            migrationBuilder.DropColumn("PaidAmount", "Documents");
            migrationBuilder.DropColumn("Discount", "Documents");
            migrationBuilder.DropColumn("Description", "Documents");

            // Backfill walk-in sales to a stable party before re-adding the NOT NULL column.
            migrationBuilder.DropForeignKey("FK_Documents_Parties_PartyId", "Documents");
            migrationBuilder.Sql("""
                DELETE FROM "Documents" WHERE "PartyId" IS NULL;
                """);
            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "Documents",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
            migrationBuilder.AddForeignKey(
                name: "FK_Documents_Parties_PartyId",
                table: "Documents",
                column: "PartyId",
                principalTable: "Parties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
