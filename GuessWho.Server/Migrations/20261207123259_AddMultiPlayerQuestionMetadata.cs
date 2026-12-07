using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiPlayerQuestionMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AskedByPlayerId",
                table: "QuestionHistories",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetPlayerId",
                table: "QuestionHistories",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetPlayerName",
                table: "QuestionHistories",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AskedByPlayerId",
                table: "QuestionHistories");

            migrationBuilder.DropColumn(
                name: "TargetPlayerId",
                table: "QuestionHistories");

            migrationBuilder.DropColumn(
                name: "TargetPlayerName",
                table: "QuestionHistories");
        }
    }
}
