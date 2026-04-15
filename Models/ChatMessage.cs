using System.ComponentModel.DataAnnotations;

namespace YousefZuaianatAPI.Models
{
    public class ChatMessage
    {
        public Guid Id { get; set; }

        [Required]
        public Guid ChatRoomId { get; set; }
        public ChatRoom ChatRoom { get; set; }

        [Required]
        public int SenderId { get; set; }
        public User Sender { get; set; }

        [Required]
        [MaxLength(2000)]
        public string MessageText { get; set; }

        public DateTime SentAt { get; set; } = DateTime.UtcNow;

        public bool IsRead { get; set; } = false;
    }
}
