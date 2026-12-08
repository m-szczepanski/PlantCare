using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlantCare.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVacationAidsAndTolerance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PassiveWateringJson",
                table: "VacationSettings",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DryToleranceDays",
                table: "PlantProfiles",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PassiveWateringJson",
                table: "VacationSettings");

            migrationBuilder.DropColumn(
                name: "DryToleranceDays",
                table: "PlantProfiles");
        }
    }
}
