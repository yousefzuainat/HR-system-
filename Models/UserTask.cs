using System.ComponentModel.DataAnnotations;

namespace YousefZuaianatAPI.Models
{
    public class UserTask
    {
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }
        public User? User { get; set; }

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty; // Task title

        public string? Description { get; set; }

        [Required]
        public YousefZuaianatAPI.Models.Enum.TaskStatus Status { get; set; } = YousefZuaianatAPI.Models.Enum.TaskStatus.Pending;

        public string? RejectionReason { get; set; } // Reason if rejected by employee

        public DateTime? DueDate { get; set; }

        public bool IsDeletedByEmployee { get; set; } = false; // Soft delete flag for employees
        
        public bool IsDeletedByManager { get; set; } = false; // Soft delete flag for managers

    }
}
