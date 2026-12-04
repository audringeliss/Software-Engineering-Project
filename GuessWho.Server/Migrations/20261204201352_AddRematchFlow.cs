using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddRematchFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompletedGamesJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "RematchCreatorAccepted",
                table: "GameSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "RematchJoinerAccepted",
                table: "GameSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RoundNumber",
                table: "GameSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletedGamesJson",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "RematchCreatorAccepted",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "RematchJoinerAccepted",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "RoundNumber",
                table: "GameSessions");
        }
    }
}
