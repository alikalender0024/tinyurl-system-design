using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinyUrl.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261206232933_AddClickEventsTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "click_events",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ShortCode = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                ClickedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                IpAddress = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                Referer = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_click_events", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_click_events_short_code_clicked_at_utc",
            table: "click_events",
            columns: new[] { "ShortCode", "ClickedAtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "click_events");
    }
}
