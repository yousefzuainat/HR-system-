using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YousefZuaianatAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyIdToUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Users");
        }
    }
}
