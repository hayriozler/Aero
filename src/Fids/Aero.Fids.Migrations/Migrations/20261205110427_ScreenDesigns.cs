using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Fids.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261205110427_ScreenDesigns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "ScreenDesignId",
            table: "DisplayClient",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ScreenDesign",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                ScreenType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                PublishedVersionId = table.Column<long>(type: "bigint", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScreenDesign", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ScreenDesignVersion",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ScreenDesignId = table.Column<long>(type: "bigint", nullable: false),
                Number = table.Column<int>(type: "integer", nullable: false),
                EntryFile = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScreenDesignVersion", x => x.Id);
                table.ForeignKey(
                    name: "FK_ScreenDesignVersion_ScreenDesign_ScreenDesignId",
                    column: x => x.ScreenDesignId,
                    principalTable: "ScreenDesign",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ScreenDesignFile",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ScreenDesignVersionId = table.Column<long>(type: "bigint", nullable: false),
                Path = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Content = table.Column<byte[]>(type: "bytea", nullable: false),
                Size = table.Column<int>(type: "integer", nullable: false),
                Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScreenDesignFile", x => x.Id);
                table.ForeignKey(
                    name: "FK_ScreenDesignFile_ScreenDesignVersion_ScreenDesignVersionId",
                    column: x => x.ScreenDesignVersionId,
                    principalTable: "ScreenDesignVersion",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DisplayClient_ScreenDesignId",
            table: "DisplayClient",
            column: "ScreenDesignId");

        migrationBuilder.CreateIndex(
            name: "IX_ScreenDesign_Name",
            table: "ScreenDesign",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ScreenDesign_ScreenType",
            table: "ScreenDesign",
            column: "ScreenType",
            unique: true,
            filter: "\"IsDefault\"");

        migrationBuilder.CreateIndex(
            name: "IX_ScreenDesignFile_ScreenDesignVersionId_Path",
            table: "ScreenDesignFile",
            columns: new[] { "ScreenDesignVersionId", "Path" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ScreenDesignVersion_ScreenDesignId_Number",
            table: "ScreenDesignVersion",
            columns: new[] { "ScreenDesignId", "Number" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_DisplayClient_ScreenDesign_ScreenDesignId",
            table: "DisplayClient",
            column: "ScreenDesignId",
            principalTable: "ScreenDesign",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_DisplayClient_ScreenDesign_ScreenDesignId",
            table: "DisplayClient");

        migrationBuilder.DropTable(
            name: "ScreenDesignFile");

        migrationBuilder.DropTable(
            name: "ScreenDesignVersion");

        migrationBuilder.DropTable(
            name: "ScreenDesign");

        migrationBuilder.DropIndex(
            name: "IX_DisplayClient_ScreenDesignId",
            table: "DisplayClient");

        migrationBuilder.DropColumn(
            name: "ScreenDesignId",
            table: "DisplayClient");
    }
}
