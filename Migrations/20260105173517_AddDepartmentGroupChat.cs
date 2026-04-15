using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YousefZuaianatAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentGroupChat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "ChatRooms",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatRooms_DepartmentId",
                table: "ChatRooms",
                column: "DepartmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_ChatRooms_Departments_DepartmentId",
                table: "ChatRooms",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChatRooms_Departments_DepartmentId",
                table: "ChatRooms");

            migrationBuilder.DropIndex(
                name: "IX_ChatRooms_DepartmentId",
                table: "ChatRooms");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "ChatRooms");
        }
    }
}
