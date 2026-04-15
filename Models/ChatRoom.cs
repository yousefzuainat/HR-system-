using System.ComponentModel.DataAnnotations;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Models
{
    public class ChatRoom
    {
        public string? Name { get; set; }
        public Guid Id { get; set; }

        [Required]
        public RoomType RoomType { get; set; }

        public bool IsLocked { get; set; } = false;

        // Department Head who locked the room (if locked)
        public int? LockedById { get; set; }
        public User? LockedBy { get; set; }

        // For department group chats
        public int? DepartmentId { get; set; }
        public Department? Department { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        public ICollection<ChatParticipant> Participants { get; set; } = new List<ChatParticipant>();
        public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
    }
}
