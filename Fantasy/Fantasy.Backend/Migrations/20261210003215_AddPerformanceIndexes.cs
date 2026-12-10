using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fantasy.Backend.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Matches_TournamentId",
                table: "Matches");

            migrationBuilder.CreateIndex(
                name: "IX_Predictions_GroupId_UserId",
                table: "Predictions",
                columns: new[] { "GroupId", "UserId" })
                .Annotation("SqlServer:Include", new[] { "MatchId", "Points" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_TournamentId_IsClosed_Date",
                table: "Matches",
                columns: new[] { "TournamentId", "IsClosed", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Predictions_GroupId_UserId",
                table: "Predictions");

            migrationBuilder.DropIndex(
                name: "IX_Matches_TournamentId_IsClosed_Date",
                table: "Matches");

            migrationBuilder.CreateIndex(
                name: "IX_Matches_TournamentId",
                table: "Matches",
                column: "TournamentId");
        }
    }
}
