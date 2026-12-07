using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddBoardLayoutPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BoardCardIdsJson",
                table: "GameSessions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "BoardSize",
                table: "GameSessions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LayoutSeed",
                table: "GameSessions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProposedBoardSize",
                table: "GameSessions",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BoardCardIdsJson",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "BoardSize",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "LayoutSeed",
                table: "GameSessions");

            migrationBuilder.DropColumn(
                name: "ProposedBoardSize",
                table: "GameSessions");
        }
    }
}
