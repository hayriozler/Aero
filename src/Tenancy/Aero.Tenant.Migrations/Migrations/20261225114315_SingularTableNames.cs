using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Tenant.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225114315_SingularTableNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ClientApps_Tenant_TenantId",
            table: "ClientApps");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ClientApps",
            table: "ClientApps");

        migrationBuilder.RenameTable(
            name: "ClientApps",
            newName: "ClientApp");

        migrationBuilder.RenameIndex(
            name: "IX_ClientApps_TenantId",
            table: "ClientApp",
            newName: "IX_ClientApp_TenantId");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ClientApp",
            table: "ClientApp",
            columns: new[] { "Name", "TenantId" });

        migrationBuilder.AddForeignKey(
            name: "FK_ClientApp_Tenant_TenantId",
            table: "ClientApp",
            column: "TenantId",
            principalTable: "Tenant",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ClientApp_Tenant_TenantId",
            table: "ClientApp");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ClientApp",
            table: "ClientApp");

        migrationBuilder.RenameTable(
            name: "ClientApp",
            newName: "ClientApps");

        migrationBuilder.RenameIndex(
            name: "IX_ClientApp_TenantId",
            table: "ClientApps",
            newName: "IX_ClientApps_TenantId");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ClientApps",
            table: "ClientApps",
            columns: new[] { "Name", "TenantId" });

        migrationBuilder.AddForeignKey(
            name: "FK_ClientApps_Tenant_TenantId",
            table: "ClientApps",
            column: "TenantId",
            principalTable: "Tenant",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
