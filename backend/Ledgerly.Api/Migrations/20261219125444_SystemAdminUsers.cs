using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ledgerly.Api.Migrations
{
    /// <inheritdoc />
    public partial class SystemAdminUsers : Migration
    {
        const string SystemAdminId = "5f0c2a1e-7b3d-4c8e-9a61-3d2f8b7e4c10";
        const string SystemAdminPasswordHash = "AQAAAAIAAYagAAAAEHLIkhE4E99kC5qqEsZTsJ1mTsKwc5go8b1Em2ht5vfm2to9dZt+L0DHzUAdi9/Org==";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Owners",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Owners",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "Owners",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "Admin");

            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "Owners",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Owners_Username",
                table: "Owners",
                column: "Username",
                unique: true);

            // Seed the system admin. Only the PBKDF2 hash (ASP.NET Core PasswordHasher v3) is stored;
            // change the password after first sign-in. Skipped if the username already exists.
            migrationBuilder.Sql($"""
                INSERT INTO "Owners" ("Id", "DisplayName", "Email", "Username", "Role", "PasswordHash", "CreatedAt")
                VALUES ('{SystemAdminId}', 'Talal Saleem', NULL, 'talal', 'SystemAdmin',
                        '{SystemAdminPasswordHash}', now())
                ON CONFLICT ("Username") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""DELETE FROM "Owners" WHERE "Id" = '{SystemAdminId}';""");

            migrationBuilder.DropIndex(
                name: "IX_Owners_Username",
                table: "Owners");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Owners");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "Owners");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "Owners");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Owners",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);
        }
    }
}
