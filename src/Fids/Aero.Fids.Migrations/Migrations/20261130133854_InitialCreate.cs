using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Fids.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261130133854_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AeroConfigurationSet",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ConfigurationName = table.Column<string>(type: "text", nullable: false),
                Description = table.Column<string>(type: "text", nullable: true),
                Value = table.Column<string>(type: "text", nullable: true),
                ConfigType = table.Column<string>(type: "text", nullable: true),
                IsVisible = table.Column<bool>(type: "boolean", nullable: false),
                IsUpdateable = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "text", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedBy = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AeroConfigurationSet", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "DisplayClient",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ResourceCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                BankName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                BankPosition = table.Column<int>(type: "integer", nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DisplayClient", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "FidsSetting",
            columns: table => new
            {
                Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Value = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FidsSetting", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "FieldMapping",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TargetField = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                FlightType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                SourcePath = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                RuleOperator = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                RuleValue = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FieldMapping", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PermissionSet",
            columns: table => new
            {
                Code = table.Column<string>(type: "text", nullable: false),
                Description = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PermissionSet", x => x.Code);
            });

        migrationBuilder.CreateTable(
            name: "RolePermissionSet",
            columns: table => new
            {
                RoleName = table.Column<string>(type: "text", nullable: false),
                PermissionCode = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RolePermissionSet", x => new { x.RoleName, x.PermissionCode });
            });

        migrationBuilder.CreateTable(
            name: "Roles",
            columns: table => new
            {
                Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                Description = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "text", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedBy = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Roles", x => x.Name);
            });

        migrationBuilder.CreateTable(
            name: "SignageImage",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                ImageData = table.Column<byte[]>(type: "bytea", nullable: false),
                ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SignageImage", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "StatusMapping",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Dimension = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                FlightType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                ExternalValue = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                InternalValue = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StatusMapping", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                PasswordHash = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                RealName = table.Column<string>(type: "text", nullable: true),
                PasswordExpirationDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                MultipleLoginsAllowed = table.Column<int>(type: "integer", nullable: true),
                ExpirationDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                LastLoginAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "text", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedBy = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "RefreshTokenSet",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                UserId = table.Column<int>(type: "integer", nullable: false),
                TokenHash = table.Column<string>(type: "text", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshTokenSet", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshTokenSet_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserRoles",
            columns: table => new
            {
                UserId = table.Column<int>(type: "integer", nullable: false),
                RoleName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "text", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserRoles", x => new { x.UserId, x.RoleName });
                table.ForeignKey(
                    name: "FK_UserRoles_Roles_RoleName",
                    column: x => x.RoleName,
                    principalTable: "Roles",
                    principalColumn: "Name",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_UserRoles_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DisplayClient_Name",
            table: "DisplayClient",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FieldMapping_TargetField_FlightType",
            table: "FieldMapping",
            columns: new[] { "TargetField", "FlightType" });

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokenSet_UserId",
            table: "RefreshTokenSet",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_StatusMapping_Dimension_FlightType_ExternalValue",
            table: "StatusMapping",
            columns: new[] { "Dimension", "FlightType", "ExternalValue" });

        migrationBuilder.CreateIndex(
            name: "IX_UserRoles_RoleName",
            table: "UserRoles",
            column: "RoleName");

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
            name: "AeroConfigurationSet");

        migrationBuilder.DropTable(
            name: "DisplayClient");

        migrationBuilder.DropTable(
            name: "FidsSetting");

        migrationBuilder.DropTable(
            name: "FieldMapping");

        migrationBuilder.DropTable(
            name: "PermissionSet");

        migrationBuilder.DropTable(
            name: "RefreshTokenSet");

        migrationBuilder.DropTable(
            name: "RolePermissionSet");

        migrationBuilder.DropTable(
            name: "SignageImage");

        migrationBuilder.DropTable(
            name: "StatusMapping");

        migrationBuilder.DropTable(
            name: "UserRoles");

        migrationBuilder.DropTable(
            name: "Roles");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
