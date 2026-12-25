using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225112743_AddRejectedMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RejectedMessages",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                RawMessage = table.Column<string>(type: "TEXT", maxLength: 10000, nullable: true),
                Title = table.Column<string>(type: "VARCHAR", maxLength: 200, nullable: false),
                Detail = table.Column<string>(type: "VARCHAR", maxLength: 500, nullable: false),
                ClientIp = table.Column<string>(type: "VARCHAR", maxLength: 45, nullable: true),
                ClientId = table.Column<string>(type: "VARCHAR", maxLength: 100, nullable: true),
                TenantId = table.Column<string>(type: "VARCHAR", maxLength: 100, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RejectedMessageId", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RejectedMessages_CreatedAtUtc",
            schema: "ops",
            table: "RejectedMessages",
            column: "CreatedAtUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RejectedMessages",
            schema: "ops");
    }
}
