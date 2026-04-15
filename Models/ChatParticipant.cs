using System.ComponentModel.DataAnnotations;

namespace YousefZuaianatAPI.Models
{
    public enum ParticipantRole
    {
        Participant = 1,  // Can send and receive messages
        Observer = 2,     // Can only view messages (Admin)
        Admin = 3         // Group Admin (Department Head)
    }

    public class ChatParticipant
    {
        public Guid Id { get; set; }

        [Required]
        public Guid ChatRoomId { get; set; }
        public ChatRoom ChatRoom { get; set; }

        [Required]
        public int UserId { get; set; }
        public User User { get; set; }

        public ParticipantRole Role { get; set; } = ParticipantRole.Participant;

        public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    }
}
