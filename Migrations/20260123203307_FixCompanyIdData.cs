using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YousefZuaianatAPI.Migrations
{
    /// <inheritdoc />
    public partial class FixCompanyIdData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Set CompanyId = Id for Admins (Role = 1) if currently NULL
            migrationBuilder.Sql("UPDATE Users SET CompanyId = Id WHERE Role = 1 AND CompanyId IS NULL");

            // 2. Set CompanyId for everyone else (Role != 1) to the Admin's Id
            // Assuming there is at least one admin. We take the TOP 1.
            migrationBuilder.Sql("UPDATE Users SET CompanyId = (SELECT TOP 1 Id FROM Users WHERE Role = 1) WHERE CompanyId IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
