using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laundry.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261128152654_AddPromotionsDiscountsComplimentary : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "DiscountAmount",
            table: "SubscriptionPayments",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<string>(
            name: "PromoCode",
            table: "SubscriptionPayments",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "DiscountAmount",
            table: "Invoices",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<string>(
            name: "DiscountReason",
            table: "Invoices",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "NetSales",
            table: "Invoices",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "MaxAttendantDiscountPercent",
            table: "Businesses",
            type: "numeric(5,2)",
            precision: 5,
            scale: 2,
            nullable: false,
            defaultValue: 10m);

        migrationBuilder.CreateTable(
            name: "PromoCodes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                DiscountType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                ValidFromUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ValidUntilUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                MaxRedemptions = table.Column<int>(type: "integer", nullable: true),
                RedemptionCount = table.Column<int>(type: "integer", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PromoCodes", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PromoCodes_Code",
            table: "PromoCodes",
            column: "Code",
            unique: true);
        // Existing invoices had no discount: their net sales equal the subtotal.
            migrationBuilder.Sql("UPDATE \"Invoices\" SET \"NetSales\" = \"Subtotal\" - \"DiscountAmount\";");
        }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PromoCodes");

        migrationBuilder.DropColumn(
            name: "DiscountAmount",
            table: "SubscriptionPayments");

        migrationBuilder.DropColumn(
            name: "PromoCode",
            table: "SubscriptionPayments");

        migrationBuilder.DropColumn(
            name: "DiscountAmount",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "DiscountReason",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "NetSales",
            table: "Invoices");

        migrationBuilder.DropColumn(
            name: "MaxAttendantDiscountPercent",
            table: "Businesses");
    }
}
