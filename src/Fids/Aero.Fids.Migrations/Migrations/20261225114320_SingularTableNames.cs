using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Fids.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225114320_SingularTableNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_RefreshTokenSet_Users_UserId",
            table: "RefreshTokenSet");

        migrationBuilder.DropForeignKey(
            name: "FK_UserRoles_Roles_RoleName",
            table: "UserRoles");

        migrationBuilder.DropForeignKey(
            name: "FK_UserRoles_Users_UserId",
            table: "UserRoles");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Users",
            table: "Users");

        migrationBuilder.DropPrimaryKey(
            name: "PK_UserRoles",
            table: "UserRoles");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Roles",
            table: "Roles");

        migrationBuilder.RenameTable(
            name: "Users",
            newName: "User");

        migrationBuilder.RenameTable(
            name: "UserRoles",
            newName: "UserRole");

        migrationBuilder.RenameTable(
            name: "Roles",
            newName: "Role");

        migrationBuilder.RenameIndex(
            name: "IX_Users_Username",
            table: "User",
            newName: "IX_User_Username");

        migrationBuilder.RenameIndex(
            name: "IX_UserRoles_RoleName",
            table: "UserRole",
            newName: "IX_UserRole_RoleName");

        migrationBuilder.AddPrimaryKey(
            name: "PK_User",
            table: "User",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_UserRole",
            table: "UserRole",
            columns: new[] { "UserId", "RoleName" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_Role",
            table: "Role",
            column: "Name");

        migrationBuilder.AddForeignKey(
            name: "FK_RefreshTokenSet_User_UserId",
            table: "RefreshTokenSet",
            column: "UserId",
            principalTable: "User",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_UserRole_Role_RoleName",
            table: "UserRole",
            column: "RoleName",
            principalTable: "Role",
            principalColumn: "Name",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_UserRole_User_UserId",
            table: "UserRole",
            column: "UserId",
            principalTable: "User",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_RefreshTokenSet_User_UserId",
            table: "RefreshTokenSet");

        migrationBuilder.DropForeignKey(
            name: "FK_UserRole_Role_RoleName",
            table: "UserRole");

        migrationBuilder.DropForeignKey(
            name: "FK_UserRole_User_UserId",
            table: "UserRole");

        migrationBuilder.DropPrimaryKey(
            name: "PK_UserRole",
            table: "UserRole");

        migrationBuilder.DropPrimaryKey(
            name: "PK_User",
            table: "User");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Role",
            table: "Role");

        migrationBuilder.RenameTable(
            name: "UserRole",
            newName: "UserRoles");

        migrationBuilder.RenameTable(
            name: "User",
            newName: "Users");

        migrationBuilder.RenameTable(
            name: "Role",
            newName: "Roles");

        migrationBuilder.RenameIndex(
            name: "IX_UserRole_RoleName",
            table: "UserRoles",
            newName: "IX_UserRoles_RoleName");

        migrationBuilder.RenameIndex(
            name: "IX_User_Username",
            table: "Users",
            newName: "IX_Users_Username");

        migrationBuilder.AddPrimaryKey(
            name: "PK_UserRoles",
            table: "UserRoles",
            columns: new[] { "UserId", "RoleName" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_Users",
            table: "Users",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Roles",
            table: "Roles",
            column: "Name");

        migrationBuilder.AddForeignKey(
            name: "FK_RefreshTokenSet_Users_UserId",
            table: "RefreshTokenSet",
            column: "UserId",
            principalTable: "Users",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_UserRoles_Roles_RoleName",
            table: "UserRoles",
            column: "RoleName",
            principalTable: "Roles",
            principalColumn: "Name",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_UserRoles_Users_UserId",
            table: "UserRoles",
            column: "UserId",
            principalTable: "Users",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
