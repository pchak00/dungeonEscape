using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DungeonEscape.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialGameStore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompletedRuns",
                columns: table => new
                {
                    RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerName = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    DungeonName = table.Column<string>(type: "TEXT", nullable: false),
                    DungeonId = table.Column<int>(type: "INTEGER", nullable: true),
                    Mode = table.Column<int>(type: "INTEGER", nullable: false),
                    Difficulty = table.Column<int>(type: "INTEGER", nullable: true),
                    Seed = table.Column<int>(type: "INTEGER", nullable: true),
                    GenerationConfiguration = table.Column<string>(type: "TEXT", nullable: false),
                    ScoringVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Pathfinding = table.Column<int>(type: "INTEGER", nullable: false),
                    CollectedKeys = table.Column<int>(type: "INTEGER", nullable: false),
                    RequiredKeys = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnCount = table.Column<long>(type: "INTEGER", nullable: false),
                    CaptureCount = table.Column<int>(type: "INTEGER", nullable: false),
                    RemainingLives = table.Column<int>(type: "INTEGER", nullable: false),
                    Score = table.Column<long>(type: "INTEGER", nullable: false),
                    Ranked = table.Column<bool>(type: "INTEGER", nullable: false),
                    CompletedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompletedRuns", x => x.RunId);
                });

            migrationBuilder.CreateTable(
                name: "GameSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Snapshot = table.Column<string>(type: "TEXT", nullable: false),
                    SnapshotVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastAccessedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastUpdatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CurrentRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Mode = table.Column<int>(type: "INTEGER", nullable: false),
                    Difficulty = table.Column<int>(type: "INTEGER", nullable: true),
                    Pathfinding = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnCount = table.Column<long>(type: "INTEGER", nullable: false),
                    CaptureCount = table.Column<int>(type: "INTEGER", nullable: false),
                    FinalScore = table.Column<long>(type: "INTEGER", nullable: true),
                    EventsJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameSessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompletedRuns_Ranked_Difficulty_Seed",
                table: "CompletedRuns",
                columns: new[] { "Ranked", "Difficulty", "Seed" });

            migrationBuilder.CreateIndex(
                name: "IX_CompletedRuns_Ranked_Score_TurnCount_CompletedUtc_RunId",
                table: "CompletedRuns",
                columns: new[] { "Ranked", "Score", "TurnCount", "CompletedUtc", "RunId" },
                descending: new[] { false, true, false, false, false });

            migrationBuilder.CreateIndex(
                name: "IX_CompletedRuns_SessionId_CompletedUtc",
                table: "CompletedRuns",
                columns: new[] { "SessionId", "CompletedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_GameSessions_LastAccessedUtc",
                table: "GameSessions",
                column: "LastAccessedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_GameSessions_TokenHash",
                table: "GameSessions",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompletedRuns");

            migrationBuilder.DropTable(
                name: "GameSessions");
        }
    }
}
