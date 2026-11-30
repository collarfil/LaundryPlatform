using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laundry.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261128134822_InitialSaasSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Businesses",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                OwnerName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PhoneNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                BranchName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                VatEnabled = table.Column<bool>(type: "boolean", nullable: false),
                VatRatePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                InvoicePrefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                LastInvoiceNumber = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                SuspensionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Businesses", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SubscriptionPayments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                SubscriptionPlanId = table.Column<Guid>(type: "uuid", nullable: false),
                Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                PaymentReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ProviderTransactionId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                ExpectedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                ExpectedCurrency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                VerifiedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                VerifiedCurrency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                IsVerifiedAndPaid = table.Column<bool>(type: "boolean", nullable: false),
                FailureReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SubscriptionPayments", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SubscriptionPlans",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                DurationInYears = table.Column<int>(type: "integer", nullable: false),
                YearlyPriceAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                YearlyPriceCurrency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SubscriptionPlans", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TenantSubscriptions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                SubscriptionPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                IsLifetimeFree = table.Column<bool>(type: "boolean", nullable: false),
                CurrentPeriodStartUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CurrentPeriodEndUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastPaymentReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantSubscriptions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Customers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                FullName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                PhoneNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Customers", x => x.Id);
                table.ForeignKey(
                    name: "FK_Customers_Businesses_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Businesses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "GarmentItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                SortOrder = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GarmentItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_GarmentItems_Businesses_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Businesses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ServiceTypes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                SortOrder = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ServiceTypes", x => x.Id);
                table.ForeignKey(
                    name: "FK_ServiceTypes_Businesses_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Businesses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                FullName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                Username = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PhoneNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                PasswordHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastLoginAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
                table.ForeignKey(
                    name: "FK_Users_Businesses_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Businesses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Invoices",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                SequenceNumber = table.Column<int>(type: "integer", nullable: false),
                InvoiceNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                CustomerName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                CustomerPhone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpectedReadyAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                VatRatePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                VatAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                GrandTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                AmountPaid = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                BalanceDue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                PaymentStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                StatusUpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CollectedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invoices", x => x.Id);
                table.ForeignKey(
                    name: "FK_Invoices_Businesses_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Businesses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Invoices_Customers_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "Customers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PriceListItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                GarmentItemId = table.Column<Guid>(type: "uuid", nullable: false),
                ServiceTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PriceListItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_PriceListItems_GarmentItems_GarmentItemId",
                    column: x => x.GarmentItemId,
                    principalTable: "GarmentItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PriceListItems_ServiceTypes_ServiceTypeId",
                    column: x => x.ServiceTypeId,
                    principalTable: "ServiceTypes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "InvoiceLines",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                LineNumber = table.Column<int>(type: "integer", nullable: false),
                GarmentItemId = table.Column<Guid>(type: "uuid", nullable: false),
                GarmentName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                ServiceTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                ServiceName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                LineTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoiceLines", x => x.Id);
                table.ForeignKey(
                    name: "FK_InvoiceLines_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "InvoicePayments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                ReceivedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                ReceivedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                PaidAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoicePayments", x => x.Id);
                table.ForeignKey(
                    name: "FK_InvoicePayments_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "InvoiceStatusChanges",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                FromStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                ToStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                ChangedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                ChangedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoiceStatusChanges", x => x.Id);
                table.ForeignKey(
                    name: "FK_InvoiceStatusChanges_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Businesses_Email",
            table: "Businesses",
            column: "Email");

        migrationBuilder.CreateIndex(
            name: "IX_Customers_TenantId_PhoneNumber",
            table: "Customers",
            columns: new[] { "TenantId", "PhoneNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GarmentItems_TenantId_Name",
            table: "GarmentItems",
            columns: new[] { "TenantId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_InvoiceLines_InvoiceId",
            table: "InvoiceLines",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_InvoicePayments_InvoiceId",
            table: "InvoicePayments",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_InvoicePayments_TenantId_PaidAtUtc",
            table: "InvoicePayments",
            columns: new[] { "TenantId", "PaidAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_CustomerId",
            table: "Invoices",
            column: "CustomerId");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_TenantId_CreatedAtUtc",
            table: "Invoices",
            columns: new[] { "TenantId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_TenantId_CustomerPhone",
            table: "Invoices",
            columns: new[] { "TenantId", "CustomerPhone" });

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_TenantId_InvoiceNumber",
            table: "Invoices",
            columns: new[] { "TenantId", "InvoiceNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_TenantId_Status",
            table: "Invoices",
            columns: new[] { "TenantId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_InvoiceStatusChanges_InvoiceId",
            table: "InvoiceStatusChanges",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_PriceListItems_GarmentItemId",
            table: "PriceListItems",
            column: "GarmentItemId");

        migrationBuilder.CreateIndex(
            name: "IX_PriceListItems_ServiceTypeId",
            table: "PriceListItems",
            column: "ServiceTypeId");

        migrationBuilder.CreateIndex(
            name: "IX_PriceListItems_TenantId_GarmentItemId_ServiceTypeId",
            table: "PriceListItems",
            columns: new[] { "TenantId", "GarmentItemId", "ServiceTypeId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ServiceTypes_TenantId_Name",
            table: "ServiceTypes",
            columns: new[] { "TenantId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SubscriptionPayments_PaymentReference",
            table: "SubscriptionPayments",
            column: "PaymentReference",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SubscriptionPayments_TenantId",
            table: "SubscriptionPayments",
            column: "TenantId");

        migrationBuilder.CreateIndex(
            name: "IX_SubscriptionPlans_Code",
            table: "SubscriptionPlans",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TenantSubscriptions_TenantId",
            table: "TenantSubscriptions",
            column: "TenantId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_TenantId",
            table: "Users",
            column: "TenantId");

        migrationBuilder.CreateIndex(
            name: "IX_Users_Username",
            table: "Users",
            column: "Username",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "InvoiceLines");

        migrationBuilder.DropTable(
            name: "InvoicePayments");

        migrationBuilder.DropTable(
            name: "InvoiceStatusChanges");

        migrationBuilder.DropTable(
            name: "PriceListItems");

        migrationBuilder.DropTable(
            name: "SubscriptionPayments");

        migrationBuilder.DropTable(
            name: "SubscriptionPlans");

        migrationBuilder.DropTable(
            name: "TenantSubscriptions");

        migrationBuilder.DropTable(
            name: "Users");

        migrationBuilder.DropTable(
            name: "Invoices");

        migrationBuilder.DropTable(
            name: "GarmentItems");

        migrationBuilder.DropTable(
            name: "ServiceTypes");

        migrationBuilder.DropTable(
            name: "Customers");

        migrationBuilder.DropTable(
            name: "Businesses");
    }
}
