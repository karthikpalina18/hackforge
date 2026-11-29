using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HackForge.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGitHubIdentityProvider : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_GoogleIdentities_UserId",
                table: "GoogleIdentities");

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "GoogleIdentities",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "google");

            migrationBuilder.CreateIndex(
                name: "IX_GoogleIdentities_UserId_Provider",
                table: "GoogleIdentities",
                columns: new[] { "UserId", "Provider" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_GoogleIdentities_UserId_Provider",
                table: "GoogleIdentities");

            migrationBuilder.DropColumn(
                name: "Provider",
                table: "GoogleIdentities");

            migrationBuilder.CreateIndex(
                name: "IX_GoogleIdentities_UserId",
                table: "GoogleIdentities",
                column: "UserId",
                unique: true);
        }
    }
}
