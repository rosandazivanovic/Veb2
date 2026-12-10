using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseService.Migrations
{
    /// <inheritdoc />
    public partial class IndeksTravelPlanId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Expenses_TravelPlanId",
                table: "Expenses",
                column: "TravelPlanId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Expenses_TravelPlanId",
                table: "Expenses");
        }
    }
}
