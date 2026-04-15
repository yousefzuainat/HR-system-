using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YousefZuaianatAPI.Migrations
{
    /// <inheritdoc />
    public partial class Yousef_Fix_All : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
             // Migration skipped because tables already exist in the database.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attendances");

            migrationBuilder.DropTable(
                name: "LeaveBalances");
        }
    }
}
