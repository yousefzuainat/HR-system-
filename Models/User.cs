using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System.Data;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Models
{
    public class User 
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Name is required")]
        [StringLength(100)]
        public string Name { get; set; }

        [EmailAddress]
        [Required]
        public string Email { get; set; }

        [Required]
        public string PasswordHash { get; set; }

        public int? CompanyId { get; set; } // Link to the Company (usually Admin's User ID)


        public int? DepartmentId { get; set; }
        public Department? Department { get; set; }

        public int? ManagerId { get; set; }
        public User? Manager { get; set; }

        public Role Role { get; set; }

        public decimal Salary { get; set; } = 0; // الراتب
 
        public decimal Deductions { get; set; } = 0; // الخصومات (السلف)

        // Accumulated Counters for Salary Logic
        public double DelayHours { get; set; } = 0; // ساعات التأخير التراكمية
        public double OvertimeHours { get; set; } = 0; // ساعات العمل الإضافي التراكمية
        public int UnpaidLeaveDays { get; set; } = 0; // أيام الإجازة بدون راتب التراكمية

        // Navigation property for requests made by the user
        public ICollection<Request> Requests { get; set; } = new List<Request>();

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public string? RefreshToken { get; set; }

        public DateTime? RefreshTokenExpiryTime { get; set; }

        public bool IsEmailConfirmed { get; set; } = false;
        public string? ConfirmationCode { get; set; }
        public DateTime? ConfirmationCodeExpiry { get; set; }
    }
}
