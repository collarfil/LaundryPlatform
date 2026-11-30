using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laundry.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261128173830_OwnerRegistration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DeviceId",
            table: "AuditEvents",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "BlockedClients",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DeviceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                BlockedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                BlockedUntilUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LiftedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlockedClients", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Users_SingleSuperAdmin",
            table: "Users",
            column: "Role",
            unique: true,
            filter: "\"Role\" = 'SuperAdmin'");

        migrationBuilder.CreateIndex(
            name: "IX_AuditEvents_Action_AtUtc",
            table: "AuditEvents",
            columns: new[] { "Action", "AtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_BlockedClients_DeviceId",
            table: "BlockedClients",
            column: "DeviceId");

        migrationBuilder.CreateIndex(
            name: "IX_BlockedClients_IpAddress",
            table: "BlockedClients",
            column: "IpAddress");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BlockedClients");

        migrationBuilder.DropIndex(
            name: "IX_Users_SingleSuperAdmin",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_AuditEvents_Action_AtUtc",
            table: "AuditEvents");

        migrationBuilder.DropColumn(
            name: "DeviceId",
            table: "AuditEvents");
    }
}
