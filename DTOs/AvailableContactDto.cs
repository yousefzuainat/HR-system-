namespace YousefZuaianatAPI.DTOs
{
    public class AvailableContactDto
    {
        public int UserId { get; set; }
        public string Name { get; set; }
        public string? DepartmentName { get; set; }
        public string Role { get; set; }
        public Guid? ExistingChatRoomId { get; set; } // If chat room already exists
    }
}
