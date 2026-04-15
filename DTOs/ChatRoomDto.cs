namespace YousefZuaianatAPI.DTOs
{
    public class ChatRoomDto
    {
        public Guid Id { get; set; }
        public string RoomType { get; set; }
        public bool IsLocked { get; set; }
        public string? OtherParticipantName { get; set; }
        public int? OtherParticipantId { get; set; }
        public string? DepartmentName { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastMessageAt { get; set; }
        public string? LastMessageText { get; set; }
        public int UnreadCount { get; set; }
    }
}
