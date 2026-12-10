using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddMysteryDetectiveSessionColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PendingQuestionAnsweredPlayerIdsJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PendingQuestionAnswersJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PendingQuestionTargetPlayerIdsJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PlayerBonusPointsJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PendingQuestionAnsweredPlayerIdsJson",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "PendingQuestionAnswersJson",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "PendingQuestionTargetPlayerIdsJson",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "PlayerBonusPointsJson",
                table: "GameSessions");
        }
    }
}
