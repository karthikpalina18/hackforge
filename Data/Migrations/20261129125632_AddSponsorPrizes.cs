using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HackForge.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSponsorPrizes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SponsorPrizes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HackathonId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Sponsor = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Challenge = table.Column<string>(type: "nvarchar(1200)", maxLength: 1200, nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SponsorPrizes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SponsorPrizes_Hackathons_HackathonId",
                        column: x => x.HackathonId,
                        principalTable: "Hackathons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SponsorPrizes_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SponsorPrizes_HackathonId",
                table: "SponsorPrizes",
                column: "HackathonId");

            migrationBuilder.CreateIndex(
                name: "IX_SponsorPrizes_ProjectId",
                table: "SponsorPrizes",
                column: "ProjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SponsorPrizes");
        }
    }
}
