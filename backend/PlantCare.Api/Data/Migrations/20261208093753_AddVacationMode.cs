using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlantCare.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVacationMode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VacationSettings",
                columns: table => new
                {
                    Id = table.Column<int>(nullable: false),
                    Enabled = table.Column<bool>(nullable: false),
                    DepartureDate = table.Column<System.DateTime>(nullable: true),
                    ReturnDate = table.Column<System.DateTime>(nullable: true),
                    PreWaterReminderSentAt = table.Column<System.DateTime>(nullable: true),
                },
                constraints: table => table.PrimaryKey("PK_VacationSettings", x => x.Id));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VacationSettings");
        }
    }
}
