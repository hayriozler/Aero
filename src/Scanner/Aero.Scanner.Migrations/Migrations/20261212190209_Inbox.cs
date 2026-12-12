using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261212190209_Inbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "messaging");

        migrationBuilder.CreateTable(
            name: "InboxMessages",
            schema: "messaging",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false),
                OrderingKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Payload = table.Column<string>(type: "jsonb", nullable: false),
                OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ReceivedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Replay = table.Column<bool>(type: "boolean", nullable: false),
                Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                WaitingFor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                BlocksKey = table.Column<bool>(type: "boolean", nullable: false),
                Attempts = table.Column<int>(type: "integer", nullable: false),
                NextAttemptAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ProcessedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InboxMessages", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InboxMessages_Open",
            schema: "messaging",
            table: "InboxMessages",
            column: "Id",
            filter: "\"Status\" IN ('Pending', 'Waiting')");

        migrationBuilder.CreateIndex(
            name: "IX_InboxMessages_Open_OrderingKey",
            schema: "messaging",
            table: "InboxMessages",
            columns: new[] { "OrderingKey", "Id" },
            filter: "\"Status\" IN ('Pending', 'Waiting')");

        migrationBuilder.CreateIndex(
            name: "IX_InboxMessages_Source_MessageId",
            schema: "messaging",
            table: "InboxMessages",
            columns: new[] { "Source", "MessageId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_InboxMessages_WaitingFor",
            schema: "messaging",
            table: "InboxMessages",
            column: "WaitingFor",
            filter: "\"Status\" = 'Waiting'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "InboxMessages",
            schema: "messaging");
    }
}
