using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChecklistService.Migrations
{
    /// <inheritdoc />
    public partial class IndeksTravelPlanId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ChecklistItems_TravelPlanId",
                table: "ChecklistItems",
                column: "TravelPlanId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChecklistItems_TravelPlanId",
                table: "ChecklistItems");
        }
    }
}
