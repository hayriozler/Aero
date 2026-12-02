using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261130140759_AddIdentityAudits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PermissionAudit",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PermissionAudit", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "RoleAudit",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoleAudit", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "UserAudit",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserAudit", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "UserRoleAudit",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserRoleAudit", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PermissionAudit_Action_Timestamp",
            schema: "audits",
            table: "PermissionAudit",
            columns: new[] { "Action", "Timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_RoleAudit_Action_Timestamp",
            schema: "audits",
            table: "RoleAudit",
            columns: new[] { "Action", "Timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_UserAudit_Action_Timestamp",
            schema: "audits",
            table: "UserAudit",
            columns: new[] { "Action", "Timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_UserRoleAudit_Action_Timestamp",
            schema: "audits",
            table: "UserRoleAudit",
            columns: new[] { "Action", "Timestamp" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PermissionAudit",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "RoleAudit",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "UserAudit",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "UserRoleAudit",
            schema: "audits");
    }
}
