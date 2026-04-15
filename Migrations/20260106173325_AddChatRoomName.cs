using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YousefZuaianatAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddChatRoomName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "ChatRooms",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                table: "ChatRooms");
        }
    }
}
