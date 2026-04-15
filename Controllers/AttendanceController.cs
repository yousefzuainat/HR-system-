using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.Models;
using System.Security.Claims;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AttendanceController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public AttendanceController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet("GenerateQrCode")]
        [Authorize(Roles = "HR,admin")]
        public IActionResult GenerateQrCode()
        {
            // Generate a secure unique string for today
            // Format: "YousefZuaianat_Attendance_yyyyMMdd_HHmm"
            // Use Jordan Time (UTC+3)
            var now = DateTime.UtcNow.AddHours(3);
            var qrContent = $"YousefZuaianat_Attendance_{now.ToString("yyyyMMdd_HHmm")}";
            return Ok(new { QrCode = qrContent });
        }

        [HttpGet("CurrentStatus")]
        public async Task<IActionResult> CurrentStatus()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized("User ID not found.");

            // Jordan Time
            DateTime today = DateTime.UtcNow.AddHours(3).Date;
            
            var attendance = await _context.Attendances
                .FirstOrDefaultAsync(a => a.UserId == userId.Value && a.Date == today);
            
            if (attendance == null)
            {
                // Not checked in yet
                return Ok(new { Status = "None", Message = "Not checked in today" });
            }
            
            // If CheckOutTime is null => Currently Checked In
            if (attendance.CheckOutTime == null)
            {
                 return Ok(new { Status = "CheckIn", Message = "Currently checked in" });
            }
            else
            {
                 // Checked Out
                 return Ok(new { Status = "CheckOut", Message = "checked out" });
            }
        }

        [HttpGet("MyAttendance")]
        [Authorize]
        public async Task<IActionResult> MyAttendance()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized("User ID not found.");

            var records = await _context.Attendances
                .Where(a => a.UserId == userId.Value)
                .OrderByDescending(a => a.Date)
                .Select(a => new 
                {
                    Date = a.Date.ToString("yyyy-MM-dd"),
                    // Stored times are TimeSpans. When displaying, we might assume they are "Today's" time or just raw times.
                    // Since we store TimeOfDay from the Jordan-adjusted DateTime, these TimeSpans are already "Jordan Time".
                    // Adding them to DateTime.Today might result in local server vs Jordan confusion if displayed as Date+Time.
                    // But formatted as "hh:mm tt" is fine as long as the TimeSpan is correct.
                    CheckIn = a.CheckInTime != null ? DateTime.Today.Add(a.CheckInTime.Value).ToString("hh:mm tt") : "-",
                    CheckOut = a.CheckOutTime != null ? DateTime.Today.Add(a.CheckOutTime.Value).ToString("hh:mm tt") : "-",
                    WorkHours = a.WorkHours != null ? a.WorkHours.Value.ToString("F2") : "0.00",
                    Status = a.Status.ToString()
                })
                .ToListAsync();

            return Ok(records);
        }

        [HttpPost("MarkAttendance")]
        [Authorize]
        public async Task<IActionResult> MarkAttendance([FromBody] string qrContent)
        {
            // 1. Validate Format
            // Expected Format: "YousefZuaianat_Attendance_yyyyMMdd_HHmm"
            var parts = qrContent.Split('_');
            if (parts.Length != 4) return BadRequest("Invalid QR Code format.");

            string dateStr = parts[2];
            // Validate against Jordan Time
            string todayStr = DateTime.UtcNow.AddHours(3).ToString("yyyyMMdd");

            if (dateStr != todayStr)
            {
                // Allow some flexibility? Or strict? 
                // If HR generates it NOW, it should match NOW (Jordan Time).
                return BadRequest($"This QR Code is expired or invalid date. QR: {dateStr}");
            }

            // 2. Identify User
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized("User ID not found.");

            // Use Jordan Time
            var nowJordan = DateTime.UtcNow.AddHours(3);
            DateTime today = nowJordan.Date;
            DateTime scanTime = nowJordan;

            // 3. Find Record
            var attendance = await _context.Attendances
                .FirstOrDefaultAsync(a => a.UserId == userId.Value && a.Date == today);

            if (attendance == null)
            {
                // Block Check-In after 5 PM (17:00)
                if (scanTime.Hour >= 17)
                {
                    return BadRequest("لا يمكن تسجيل الدخول بعد الساعة 5:00 مساءً");
                }

                // First Check-in of the day
                attendance = new Attendance
                {
                    UserId = userId.Value,
                    Date = today,
                    CheckInTime = scanTime.TimeOfDay,
                    CheckOutTime = null,
                    WorkHours = 0, 
                    Status = AttendanceStatus.Present
                };

                // --- NEW: Calculate Delay Hours ---
                // If Check-In is after 09:00 AM (TimeSpan 9,0,0)
                var workStartTime = new TimeSpan(9, 0, 0);
                if (attendance.CheckInTime > workStartTime)
                {
                    var delay = attendance.CheckInTime.Value - workStartTime;
                    // Add to user cumulative delay
                    var user = await _context.Users.FindAsync(userId.Value);
                    if (user != null)
                    {
                        user.DelayHours += delay.TotalHours;
                        _context.Users.Update(user); // Ensure update is tracked
                    }
                }
                // ----------------------------------

                _context.Attendances.Add(attendance);
                await _context.SaveChangesAsync();

                return Ok(new { Message = "تم تسجيل الدخول بنجاح", Status = "CheckIn", Time = attendance.CheckInTime });
            }
            else
            {
                // Record exists. Determine if Check-in or Check-out.
                if (attendance.CheckOutTime == null)
                {
                    // === CHECK OUT ===
                    // Calculate hours for this session
                    if (attendance.CheckInTime.HasValue)
                    {
                         var sessionDuration = scanTime.TimeOfDay - attendance.CheckInTime.Value;
                         attendance.WorkHours = (attendance.WorkHours ?? 0) + (decimal)sessionDuration.TotalHours;
                    }
                    
                    attendance.CheckOutTime = scanTime.TimeOfDay; 
                    
                    await _context.SaveChangesAsync();
                    return Ok(new { Message = "تم تسجيل الخروج بنجاح", Status = "CheckOut", TotalHours = attendance.WorkHours });
                }
                else
                {
                    // === CHECK IN (RESUME) ===

                    // Block Resume after 5 PM (17:00)
                    if (scanTime.Hour >= 17)
                    {
                         return BadRequest("لا يمكن استئناف العمل بعد الساعة 5:00 مساءً");
                    }

                    attendance.CheckInTime = scanTime.TimeOfDay; 
                    attendance.CheckOutTime = null; 
                    
                    await _context.SaveChangesAsync();
                    return Ok(new { Message = "تم تسجيل الدخول مرة أخرى", Status = "CheckIn", Time = attendance.CheckInTime });
                }
            }
        }

        [HttpPost("AutoCheckOut")]
        [Authorize]
        public async Task<IActionResult> AutoCheckOut()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized("User ID not found.");

            // Use System Time (User request to remove +3 offset)
            var nowJordan = DateTime.UtcNow;
            DateTime today = nowJordan.Date;
            DateTime checkOutTime = nowJordan; 

            var attendance = await _context.Attendances
                .FirstOrDefaultAsync(a => a.UserId == userId.Value && a.Date == today);

            if (attendance != null && attendance.CheckOutTime == null)
            {
                 // Is currently Checked In -> Force Check Out
                 if (attendance.CheckInTime.HasValue)
                 {
                      var sessionDuration = checkOutTime.TimeOfDay - attendance.CheckInTime.Value;
                      attendance.WorkHours = (attendance.WorkHours ?? 0) + (decimal)sessionDuration.TotalHours;
                 }
                 
                 attendance.CheckOutTime = checkOutTime.TimeOfDay;
                 // Optionally mark status? Or keep as is.
                 
                 await _context.SaveChangesAsync();
                 return Ok(new { Message = "تم تسجيل الخروج التلقائي (خارج المنطقة)", Status = "CheckOut" });
            }

            return Ok(new { Message = "No active session to check out", Status = "Ignore" });
        }


        // Helper to convert AttendanceStatus to Arabic
        private string GetArabicStatus(AttendanceStatus status)
        {
            return status switch
            {
                AttendanceStatus.Present => "حاضر",
                AttendanceStatus.Absent => "غائب",
                AttendanceStatus.Late => "حاضر (متأخر)",
                _ => status.ToString()
            };
        }

        // Helper to get current User ID
        private int? GetCurrentUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("id")?.Value;
            if (int.TryParse(userIdClaim, out int currentUserId))
            {
                return currentUserId;
            }
            return 1; // Fallback for testing
        }
    }
}
