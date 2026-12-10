using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerGameStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "UserId",
                table: "RoomPlayers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuestionsAskedCount",
                table: "GameSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "PlayerGameResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    RoomCode = table.Column<string>(type: "TEXT", maxLength: 6, nullable: false),
                    RoundNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    IsWin = table.Column<bool>(type: "INTEGER", nullable: false),
                    Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    QuestionCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerGameResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlayerGameResults_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoomPlayers_UserId",
                table: "RoomPlayers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerGameResults_RoomCode_RoundNumber_UserId",
                table: "PlayerGameResults",
                columns: new[] { "RoomCode", "RoundNumber", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlayerGameResults_UserId",
                table: "PlayerGameResults",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_RoomPlayers_Users_UserId",
                table: "RoomPlayers",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RoomPlayers_Users_UserId",
                table: "RoomPlayers");

            migrationBuilder.DropTable(
                name: "PlayerGameResults");

            migrationBuilder.DropIndex(
                name: "IX_RoomPlayers_UserId",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "QuestionsAskedCount",
                table: "GameSessions");
        }
    }
}
