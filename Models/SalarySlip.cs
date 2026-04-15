using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YousefZuaianatAPI.Models
{
    public class SalarySlip
    {
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }

        [ForeignKey("UserId")]
        public User User { get; set; }

        [Required]
        [StringLength(50)]
        public string Month { get; set; } // e.g., "January 2026"

        [Column(TypeName = "decimal(18,2)")]
        public decimal BaseSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal NetSalary { get; set; }

        // Monetary Deductions
        public decimal LateDeduction { get; set; }
        public decimal UnpaidDeduction { get; set; }
        public decimal OvertimeAddition { get; set; }
        public decimal SocialSecurity { get; set; }
        public decimal Insurance { get; set; }
        public decimal Advance { get; set; }

        // Associated Statistics
        public double LateHoursCount { get; set; }
        public double UnpaidDaysCount { get; set; }
        public double OvertimeHoursCount { get; set; }

        // Serialized JSON for dynamic adjustments [{"description": "Bonus", "amount": 50}]
        public string? CustomAdjustmentsJson { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
