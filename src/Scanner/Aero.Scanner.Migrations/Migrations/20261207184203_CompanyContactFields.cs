using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261207184203_CompanyContactFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Address",
            schema: "references",
            table: "Companies",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Email",
            schema: "references",
            table: "Companies",
            type: "character varying(150)",
            maxLength: 150,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Phone",
            schema: "references",
            table: "Companies",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Address",
            schema: "references",
            table: "Companies");

        migrationBuilder.DropColumn(
            name: "Email",
            schema: "references",
            table: "Companies");

        migrationBuilder.DropColumn(
            name: "Phone",
            schema: "references",
            table: "Companies");
    }
}
