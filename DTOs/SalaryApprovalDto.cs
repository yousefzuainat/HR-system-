using System.ComponentModel.DataAnnotations;

namespace YousefZuaianatAPI.DTOs
{
    public class SalaryApprovalDto
    {
        [Required]
        public int EmployeeId { get; set; }
        
        [Required]
        public string Month { get; set; } // yyyy-MM or MonthName yyyy

        // Manual overrides/approvals
        public double LateHours { get; set; }
        public int UnpaidDays { get; set; }
        public double OvertimeHours { get; set; }

        public decimal AdvanceDeduction { get; set; } // Approved deduction amount
        public decimal InsuranceAmount { get; set; }
        
        // List of custom adjustments
        public List<object> CustomAdjustments { get; set; } = new List<object>();
    }
}
