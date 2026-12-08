using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class MultiPlayerEveryoneVsEveryone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RoomPlayers_RoomCode_Role",
                table: "RoomPlayers");

            migrationBuilder.AddColumn<string>(
                name: "FlippedCardIdsJson",
                table: "RoomPlayers",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "GuessedTargetPlayerIdsJson",
                table: "RoomPlayers",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "IsHost",
                table: "RoomPlayers",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Score",
                table: "RoomPlayers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SeatIndex",
                table: "RoomPlayers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                WITH "RankedPlayers" AS (
                    SELECT "PlayerId",
                           ROW_NUMBER() OVER (
                               PARTITION BY "RoomCode"
                               ORDER BY CASE LOWER("Role")
                                   WHEN 'creator' THEN 0
                                   WHEN 'joiner' THEN 1
                                   ELSE 2
                               END, "Role", "PlayerId"
                           ) - 1 AS "SeatIndex"
                    FROM "RoomPlayers"
                )
                UPDATE "RoomPlayers"
                SET "SeatIndex" = (
                    SELECT "SeatIndex"
                    FROM "RankedPlayers"
                    WHERE "RankedPlayers"."PlayerId" = "RoomPlayers"."PlayerId"
                );
                """);

            migrationBuilder.AddColumn<string>(
                name: "TargetCardId",
                table: "RoomPlayers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CurrentTurnPlayerId",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GameMode",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "EveryoneVsEveryone");

            migrationBuilder.AddColumn<string>(
                name: "LastWrongGuessByPlayerId",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastWrongGuessTargetPlayerId",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingQuestionAskedByPlayerId",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingQuestionTargetPlayerId",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RematchAcceptedPlayerIdsJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "TargetPlayerCount",
                table: "GameSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<string>(
                name: "WinnerPlayerId",
                table: "GameSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RoomPlayers_RoomCode_Role",
                table: "RoomPlayers",
                columns: new[] { "RoomCode", "Role" });

            migrationBuilder.CreateIndex(
                name: "IX_RoomPlayers_RoomCode_SeatIndex",
                table: "RoomPlayers",
                columns: new[] { "RoomCode", "SeatIndex" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RoomPlayers_RoomCode_Role",
                table: "RoomPlayers");

            migrationBuilder.DropIndex(
                name: "IX_RoomPlayers_RoomCode_SeatIndex",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "FlippedCardIdsJson",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "GuessedTargetPlayerIdsJson",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "IsHost",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "Score",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "SeatIndex",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "TargetCardId",
                table: "RoomPlayers");

            migrationBuilder.DropColumn(
                name: "CurrentTurnPlayerId",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "GameMode",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "LastWrongGuessByPlayerId",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "LastWrongGuessTargetPlayerId",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "PendingQuestionAskedByPlayerId",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "PendingQuestionTargetPlayerId",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "RematchAcceptedPlayerIdsJson",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "TargetPlayerCount",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "WinnerPlayerId",
                table: "GameSessions");

            migrationBuilder.CreateIndex(
                name: "IX_RoomPlayers_RoomCode_Role",
                table: "RoomPlayers",
                columns: new[] { "RoomCode", "Role" },
                unique: true);
        }
    }
}
