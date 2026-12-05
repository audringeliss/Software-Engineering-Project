using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddTurnDeadlines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TurnDeadlineAt",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TurnDeadlineAt",
                table: "GameSessions");
        }
    }
}
