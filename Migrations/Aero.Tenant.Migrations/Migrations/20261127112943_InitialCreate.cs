using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Tenant.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261127112943_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:citext", ",,");

        migrationBuilder.CreateTable(
            name: "Tenant",
            columns: table => new
            {
                Id = table.Column<string>(type: "citext", maxLength: 50, nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                ConnectionStringProtected = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                HomeAirportCode = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Tenant", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ClientApp",
            columns: table => new
            {
                Name = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                TenantId = table.Column<string>(type: "citext", maxLength: 50, nullable: false),
                Secret = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                BeginDateTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                EndDateTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClientApp", x => new { x.Name, x.TenantId });
                table.ForeignKey(
                    name: "FK_ClientApp_Tenant_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenant",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TenantInterface",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "citext", maxLength: 50, nullable: false),
                InterfaceCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantInterface", x => new { x.TenantId, x.InterfaceCode });
                table.ForeignKey(
                    name: "FK_TenantInterface_Tenant_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenant",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TenantInterfaceSetting",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TenantId = table.Column<string>(type: "citext", maxLength: 50, nullable: false),
                Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Value = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantInterfaceSetting", x => x.Id);
                table.ForeignKey(
                    name: "FK_TenantInterfaceSetting_Tenant_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenant",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ClientApp_TenantId",
            table: "ClientApp",
            column: "TenantId");

        migrationBuilder.CreateIndex(
            name: "IX_Tenant_IsActive",
            table: "Tenant",
            column: "IsActive");

        migrationBuilder.CreateIndex(
            name: "IX_TenantInterfaceSetting_TenantId_Key",
            table: "TenantInterfaceSetting",
            columns: new[] { "TenantId", "Key" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ClientApp");

        migrationBuilder.DropTable(
            name: "TenantInterface");

        migrationBuilder.DropTable(
            name: "TenantInterfaceSetting");

        migrationBuilder.DropTable(
            name: "Tenant");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:citext", ",,");
    }
}
