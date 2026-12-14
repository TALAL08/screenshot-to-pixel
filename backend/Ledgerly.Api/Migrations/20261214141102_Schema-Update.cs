using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ledgerly.Api.Migrations
{
    /// <inheritdoc />
    public partial class SchemaUpdate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DocumentItem_Documents_DocumentId",
                table: "DocumentItem");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentItem_Products_ProductId",
                table: "DocumentItem");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DocumentItem",
                table: "DocumentItem");

            migrationBuilder.RenameTable(
                name: "DocumentItem",
                newName: "DocumentItems");

            migrationBuilder.RenameIndex(
                name: "IX_DocumentItem_ProductId",
                table: "DocumentItems",
                newName: "IX_DocumentItems_ProductId");

            migrationBuilder.RenameIndex(
                name: "IX_DocumentItem_DocumentId",
                table: "DocumentItems",
                newName: "IX_DocumentItems_DocumentId");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "Documents",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Documents",
                type: "timestamp with time zone",
                nullable: true);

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
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "WeightNote",
                table: "Documents",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "WeightKg",
                table: "DocumentItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddPrimaryKey(
                name: "PK_DocumentItems",
                table: "DocumentItems",
                column: "Id");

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
                name: "IX_Documents_DeletedAt",
                table: "Documents",
                column: "DeletedAt");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentPayments_DocumentId",
                table: "DocumentPayments",
                column: "DocumentId");

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentItems_Documents_DocumentId",
                table: "DocumentItems",
                column: "DocumentId",
                principalTable: "Documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentItems_Products_ProductId",
                table: "DocumentItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DocumentItems_Documents_DocumentId",
                table: "DocumentItems");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentItems_Products_ProductId",
                table: "DocumentItems");

            migrationBuilder.DropTable(
                name: "DocumentPayments");

            migrationBuilder.DropIndex(
                name: "IX_Documents_DeletedAt",
                table: "Documents");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DocumentItems",
                table: "DocumentItems");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PaidAmount",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "WeightNote",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "WeightKg",
                table: "DocumentItems");

            migrationBuilder.RenameTable(
                name: "DocumentItems",
                newName: "DocumentItem");

            migrationBuilder.RenameIndex(
                name: "IX_DocumentItems_ProductId",
                table: "DocumentItem",
                newName: "IX_DocumentItem_ProductId");

            migrationBuilder.RenameIndex(
                name: "IX_DocumentItems_DocumentId",
                table: "DocumentItem",
                newName: "IX_DocumentItem_DocumentId");

            migrationBuilder.AlterColumn<Guid>(
                name: "PartyId",
                table: "Documents",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_DocumentItem",
                table: "DocumentItem",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentItem_Documents_DocumentId",
                table: "DocumentItem",
                column: "DocumentId",
                principalTable: "Documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentItem_Products_ProductId",
                table: "DocumentItem",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
