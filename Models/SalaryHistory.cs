using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace YousefZuaianatAPI.Models
{
    public class SalaryHistory
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }
        [ForeignKey("UserId")]
        public User User { get; set; }

        public DateTime Month { get; set; } // The first day of the month (e.g., 2025-12-01)

        [Column(TypeName = "decimal(18,2)")]
        public decimal BaseSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal NetSalary { get; set; }

        // --- Components for Display ---
        public double LateHours { get; set; }
        public int UnpaidDays { get; set; }
        public double OvertimeHours { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal AdvanceDeduction { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal InsuranceAmount { get; set; }
        
        [Column(TypeName = "decimal(18,2)")]
        public decimal SocialSecurityAmount { get; set; }

        // Store custom adjustments as a JSON string to avoid complex relationships for now
        // Format: [{"description": "Bonus", "amount": 50}, ...]
        public string? CustomAdjustmentsJson { get; set; }
        
        public DateTime ApprovedAt { get; set; } = DateTime.UtcNow;
    }
}
