using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.DTOs;
using YousefZuaianatAPI.Models;
using YousefZuaianatAPI.Models.Enum;
using YousefZuaianatAPI.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    // [Authorize(Roles = "Employee")] // Commented out to allow HR/Admin/Manager to access EmployeeInfo
    [Authorize] // Allow any authenticated user
    public class EmployeeController : BaseApiController
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public EmployeeController(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        /// <summary>
        /// Retrieves tasks assigned to the current employee.
        /// </summary>

        /// <summary>
        /// Gets all tasks assigned to the current user.
        /// </summary>
        [HttpGet("MyTasks")]
        public async Task<IActionResult> GetMyTasks()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found in claims.");

            var tasks = await _context.UserTasks
                .Where(t => t.UserId == userId.Value && !t.IsDeletedByEmployee)
                .OrderByDescending(t => t.DueDate)
                .ToListAsync();

            return Ok(tasks);
        }

        /// <summary>
        /// Responds to a task by accepting or rejecting it.
        /// </summary>
        [HttpPost("RespondToTask")]
        public async Task<IActionResult> RespondToTask([FromBody] TaskResponseDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found in claims.");

            var task = await _context.UserTasks.FindAsync(dto.TaskId);
            if (task == null) return NotFound("Task not found.");

            if (task.UserId != userId.Value) return Forbid("You do not have permission to respond to this task.");

            if (dto.IsAccepted)
            {
                task.Status = YousefZuaianatAPI.Models.Enum.TaskStatus.Accepted;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(dto.RejectionReason))
                {
                    return BadRequest("Rejection reason is required when rejecting a task.");
                }
                task.Status = YousefZuaianatAPI.Models.Enum.TaskStatus.Rejected;
                task.RejectionReason = dto.RejectionReason;
            }

            await _context.SaveChangesAsync();

            // Notify the manager (if task creator is tracked, or use User.ManagerId)
            // Assuming the task was assigned by the direct manager.
            var currentUser = await _context.Users.FindAsync(userId.Value);
            if (currentUser != null && currentUser.ManagerId != null)
            {
                 string statusMsg = dto.IsAccepted ? "قبول" : "رفض";
                 await _notificationService.CreateNotification(
                    currentUser.ManagerId.Value,
                    $"تم {statusMsg} المهمة",
                    $"قام الموظف {currentUser.Name} بـ {statusMsg} المهمة: {task.Description}",
                    "Task",
                    task.Id.ToString());
            }

            return Ok(new { Message = $"Task {(dto.IsAccepted ? "Accepted" : "Rejected")}" });
        }

        /// <summary>
        /// Marks a task as Completed.
        /// </summary>
        [HttpPost("CompleteTask/{taskId}")]
        public async Task<IActionResult> CompleteTask(int taskId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found in claims.");

            var task = await _context.UserTasks.FindAsync(taskId);
            if (task == null) return NotFound("Task not found.");

            if (task.UserId != userId.Value) return Forbid("You do not have permission to complete this task.");

            // Optional: Check if task was accepted first? 
            // flexible flow: allow completing directly
            
            task.Status = YousefZuaianatAPI.Models.Enum.TaskStatus.Completed;
            await _context.SaveChangesAsync();

            // Notify Manager
             var currentUser = await _context.Users.FindAsync(userId.Value);
            if (currentUser != null && currentUser.ManagerId != null)
            {
                 await _notificationService.CreateNotification(
                    currentUser.ManagerId.Value,
                    "إنجاز مهمة",
                    $"قام الموظف {currentUser.Name} بإنجاز المهمة: {task.Description}",
                    "Task",
                    task.Id.ToString());
            }

            return Ok(new { Message = "Task marked as Completed." });
        }

        /// <summary>
        /// Allows an employee to delete a task from their list (e.g. after completion/rejection).
        /// </summary>
        [HttpDelete("DeleteTask/{taskId}")]
        public async Task<IActionResult> DeleteTask(int taskId)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var task = await _context.UserTasks.FindAsync(taskId);
            if (task == null) return NotFound("Task not found.");

            if (task.UserId != userId.Value) return Forbid("You can only delete your own tasks.");

            // Soft delete - mark as deleted by employee instead of removing from DB
            task.IsDeletedByEmployee = true;
            _context.UserTasks.Update(task);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Task deleted successfully." });
        }

        /// <summary>
        /// Submits a request (Leave/Holiday to Manager, Advance to HR).
        /// </summary>
        [HttpPost("CreateRequest")]
        public async Task<IActionResult> CreateRequest([FromBody] CreateRequestDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found in claims.");

            // 1. Calculate Amount First (Crucial for Validation)
            decimal calculatedAmount = dto.Amount ?? 1;

            if (dto.StartDate.HasValue && dto.EndDate.HasValue)
            {
                if (dto.EndDate < dto.StartDate)
                    return BadRequest("End Date cannot be before Start Date.");

                // Calculate amount based on type
                if (dto.RequestType == RequestType.Overtime)
                {
                    TimeSpan diff = dto.EndDate.Value - dto.StartDate.Value;
                    calculatedAmount = (decimal)diff.TotalHours;
                    if (calculatedAmount <= 0) 
                        return BadRequest("Overtime duration must be effectively positive (check Start/End times).");
                }
                else if (dto.RequestType != RequestType.Advance)
                {
                    // For leaves, Amount is Days (Inclusive 1 day min)
                    TimeSpan diff = dto.EndDate.Value - dto.StartDate.Value;
                    calculatedAmount = (decimal)diff.TotalDays + 1;
                }
                else
                {
                   // Advance matches DTO Amount
                   calculatedAmount = dto.Amount ?? 0;
                }
            }
            else
            {
                if (dto.RequestType != RequestType.Advance) calculatedAmount = dto.Amount ?? 1;
                else calculatedAmount = dto.Amount ?? 0;
            }

            // 2. validation Logic
            if (dto.RequestType == RequestType.Advance && calculatedAmount <= 0)
            {
                return BadRequest("Amount is required for Advance requests.");
            }

            // Check Leave Balance for Leave and SickLeave
            if (dto.RequestType == RequestType.AnnualLeave || dto.RequestType == RequestType.SickLeave)
            {
                string leaveTypeStr = (dto.RequestType == RequestType.SickLeave) ? "Sick" : "Annual";
                int maxDays = 14;
                int daysRequested = (int)calculatedAmount; 

                var leaveBalance = await _context.LeaveBalances
                    .FirstOrDefaultAsync(lb => lb.UserId == userId.Value && lb.LeaveType == leaveTypeStr);

                if (leaveBalance != null)
                {
                    if (leaveBalance.Remaining < daysRequested)
                    {
                        return BadRequest($"Insufficient {leaveTypeStr} leave balance. Your remaining balance is {leaveBalance.Remaining} days.");
                    }
                }
                else
                {
                    // If no record, assume default 14 days
                    if (maxDays < daysRequested)
                    {
                        return BadRequest($"Insufficient {leaveTypeStr} leave balance. Limit is {maxDays} days.");
                    }
                }
            }

            // Check Unpaid Leave Limit
            if (dto.RequestType == RequestType.UnpaidLeave)
            {
                int maxUnpaid = 10;
                int daysRequested = (int)calculatedAmount;

                var usedUnpaid = await _context.Requests
                   .Where(r => r.UserId == userId.Value && r.RequestType == RequestType.UnpaidLeave && r.Status == RequestStatus.Approved)
                   .SumAsync(r => r.Amount ?? 1);

                var pendingUnpaid = await _context.Requests
                    .Where(r => r.UserId == userId.Value && r.RequestType == RequestType.UnpaidLeave && r.Status == RequestStatus.Pending)
                    .SumAsync(r => r.Amount ?? 1);

                if ((usedUnpaid + pendingUnpaid + daysRequested) > maxUnpaid)
                {
                    return BadRequest($"Insufficient Unpaid Leave balance. Limit is {maxUnpaid} days. Used: {usedUnpaid}, Pending: {pendingUnpaid}.");
                }
            }

            // --- Jordanian Labor Law Constraints ---
            switch (dto.RequestType)
            {
                case RequestType.MaternityLeave:
                    if (calculatedAmount > 70)
                        return BadRequest("Maternity Leave (إجازة الأمومة) cannot exceed 70 days per Jordanian Labor Law.");
                    break;
                case RequestType.PaternityLeave:
                    if (calculatedAmount > 3)
                        return BadRequest("Paternity Leave (إجازة الأبوة) cannot exceed 3 days per Jordanian Labor Law.");
                    break;
                case RequestType.MarriageLeave:
                    if (calculatedAmount > 5) 
                        return BadRequest("Marriage Leave (إجازة الزواج) cannot exceed 5 days.");
                    break;
                case RequestType.BereavementLeave:
                    if (calculatedAmount > 3)
                        return BadRequest("Bereavement Leave (إجازة الوفاة) cannot exceed 3 days per Jordanian Labor Law.");
                    break;
                case RequestType.PilgrimageLeave:
                    if (calculatedAmount > 14)
                        return BadRequest("Pilgrimage Leave (إجازة الحج) cannot exceed 14 days (Provided once during service).");
                    break;
            }
            // ---------------------------------------

            var request = new Request
            {
                UserId = userId.Value,
                RequestType = dto.RequestType,
                Description = dto.Description,
                Amount = calculatedAmount,
                Status = RequestStatus.Pending,
                SubmittedAt = DateTime.UtcNow,
                StartDate = dto.StartDate,
                EndDate = dto.EndDate
            };

            _context.Requests.Add(request);
            await _context.SaveChangesAsync();

            // Notify Manager or HR
            try 
            {
                if (dto.RequestType == RequestType.Advance)
                {
                    // Notify all HRs
                    var hrUsers = await _context.Users.Where(u => u.Role == Role.HR).ToListAsync();
                    foreach(var hr in hrUsers)
                    {
                        await _notificationService.CreateNotification(
                            hr.Id, 
                            "طلب سلفة جديد", 
                            $"قام الموظف {User.FindFirst(ClaimTypes.Name)?.Value ?? "Unknown"} بتقديم طلب سلفة.", 
                            "Request", 
                            request.Id.ToString());
                    }
                }
                else
                {
                    // Notify Direct Manager or HR
                    var currentUser = await _context.Users.FindAsync(userId.Value);
                    if (currentUser != null)
                    {
                        Console.WriteLine($"[CreateRequest Notification] User: {currentUser.Name}, Role: {currentUser.Role} (Val: {(int)currentUser.Role}), ManagerId: {currentUser.ManagerId}");

                        // Strict Header Check: If user is DepartmentManager OR HR, route to HR Group
                        // This fixes the issue where Managers might notify themselves or their direct manager
                        if (currentUser.Role == Role.DepartmentManager || currentUser.Role == Role.HR) 
                        {
                            // Manager/HR requests -> Route to ALL HRs
                             var hrUsers = await _context.Users.Where(u => u.Role == Role.HR && u.Id != currentUser.Id).ToListAsync();
                             // If no other HR found, maybe notify Admin? For now just HR.
                             
                            Console.WriteLine($"[Manager/HR Request] Routing to HR. Found {hrUsers.Count} HRs.");
                            
                            foreach(var hr in hrUsers)
                            {
                                await _notificationService.CreateNotification(
                                    hr.Id, 
                                    "طلب إجازة جديد", 
                                    $"قام {currentUser.Role} {currentUser.Name} بتقديم طلب {dto.RequestType}.", 
                                    "Request", 
                                    request.Id.ToString());
                            }
                        }
                        else if (currentUser.ManagerId != null)
                        {
                            // Regular Employee with Manager -> notify manager
                            Console.WriteLine($"[Employee Request] Routing to Manager ID: {currentUser.ManagerId}");
                            if (currentUser.ManagerId != currentUser.Id) // Prevent self-notification
                            {
                                await _notificationService.CreateNotification(
                                    currentUser.ManagerId.Value, 
                                    "طلب إجازة جديد", 
                                    $"قام الموظف {currentUser.Name} بتقديم طلب {dto.RequestType}.", 
                                    "Request", 
                                    request.Id.ToString());
                            }
                        }
                        else
                        {
                            // Fallback: No ManagerId (and not explicitly Manager/HR role caught above) -> notify HR
                            var hrUsers = await _context.Users.Where(u => u.Role == Role.HR).ToListAsync();
                            Console.WriteLine($"[Fallback Request] Routing to HR (No ManagerId). Found {hrUsers.Count} HRs."); 
                            
                            foreach(var hr in hrUsers)
                            {
                                await _notificationService.CreateNotification(
                                    hr.Id, 
                                    "طلب إجازة جديد", 
                                    $"قام الموظف {currentUser.Name} بتقديم طلب {dto.RequestType}.", 
                                    "Request", 
                                    request.Id.ToString());
                            }
                        }
                    }
                }
            } 
            catch (Exception ex) 
            {
                // Log error but don't fail request
                Console.WriteLine($"Notification Error: {ex.Message}");
            }

            return Ok(new { Message = "Request submitted successfully", RequestId = request.Id });
        }


        [HttpGet("EmployeeInfo")]
        public async Task<IActionResult> GetEmployeeInfo()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var user = await _context.Users
                .Include(u => u.Department)
                .Include(u => u.Manager)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return NotFound("User not found.");

            var dto = new EmployeeInfoDto
            {
                Id = user.Id,
                Name = user.Name,
                Email = user.Email,
                Role = user.Role.ToString(), 
                DepartmentName = user.Department?.Name ?? "No Department",
                ManagerId = user.ManagerId,
                ManagerName = user.Manager?.Name ?? "No Manager",
                BasicSalary = user.Salary,
                Deductions = user.Deductions,
                NetSalary = user.Salary - user.Deductions,
                CompanyId = user.CompanyId
            };

            return Ok(dto);
        }


        [HttpGet("my-requests")]
        public async Task<IActionResult> GetMyRequests()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found in claims.");

            var requests = await _context.Requests
                .Where(r => r.UserId == userId.Value)
                .OrderByDescending(r => r.SubmittedAt)
                .Select(r => new PendingRequestDto
                {
                    Id = r.Id,
                    UserId = r.UserId,
                    UserName = r.User != null ? r.User.Name : "Unknown",
                    Description = r.Description,
                    Amount = r.Amount,
                    RequestType = r.RequestType,
                    Status = r.Status,
                    SubmittedAt = r.SubmittedAt,
                    StartDate = r.StartDate,
                    EndDate = r.EndDate
                })
                .ToListAsync();

            return Ok(requests);
        }



        [HttpGet("GetMyLeaveBalances")]
        public async Task<IActionResult> GetMyLeaveBalances()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found in claims.");

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null) return NotFound("User not found.");

            var balances = await _context.LeaveBalances
                .Where(lb => lb.UserId == userId.Value)
                .ToListAsync();

            var result = new List<object>();

            var annual = balances.FirstOrDefault(b => b.LeaveType == "Annual");
            result.Add(new
            {
                LeaveType = "Annual",
                Total = annual?.Total ?? 14,
                Remaining = annual?.Remaining ?? 14,
                Used = (annual?.Total ?? 14) - (annual?.Remaining ?? 14)
            });

            var sick = balances.FirstOrDefault(b => b.LeaveType == "Sick");
            result.Add(new
            {
                LeaveType = "Sick",
                Total = sick?.Total ?? 14,
                Remaining = sick?.Remaining ?? 14,
                Used = (sick?.Total ?? 14) - (sick?.Remaining ?? 14)
            });

            // Unpaid (From User Accumulator)
            int maxUnpaid = 10;
            result.Add(new { LeaveType = "Unpaid", Total = maxUnpaid, Remaining = maxUnpaid - user.UnpaidLeaveDays, Used = user.UnpaidLeaveDays });

            // Maternity (70)
            var maternityUsed = await _context.Requests
                .Where(r => r.UserId == userId.Value && r.RequestType == RequestType.MaternityLeave && r.Status == RequestStatus.Approved)
                .SumAsync(r => r.Amount ?? 0);
            result.Add(new { LeaveType = "Maternity", Total = 70, Remaining = 70 - (decimal)maternityUsed, Used = (decimal)maternityUsed });

            // Paternity (3)
            var paternityUsed = await _context.Requests
                .Where(r => r.UserId == userId.Value && r.RequestType == RequestType.PaternityLeave && r.Status == RequestStatus.Approved)
                .SumAsync(r => r.Amount ?? 0);
            result.Add(new { LeaveType = "Paternity", Total = 3, Remaining = 3 - (decimal)paternityUsed, Used = (decimal)paternityUsed });

             // Overtime (From User Accumulator)
            result.Add(new { LeaveType = "Overtime", Total = user.OvertimeHours, Remaining = user.OvertimeHours, Used = 0 });

            // Late Hours (From User Accumulator)
            result.Add(new { LeaveType = "LateHours", Total = Math.Round(user.DelayHours, 2), Remaining = 0, Used = Math.Round(user.DelayHours, 2) });

            // Monthly Work Hours (Calculated from Attendance for current month)
            var now = DateTime.UtcNow;
            var monthlyHours = await _context.Attendances
                .Where(a => a.UserId == userId.Value && a.Date.Year == now.Year && a.Date.Month == now.Month)
                .SumAsync(a => a.WorkHours ?? 0);
            
            result.Add(new { LeaveType = "MonthlyHours", Total = monthlyHours, Remaining = 0, Used = monthlyHours });


            return Ok(result);
        }

        [HttpDelete("DeleteRequest/{id}")]
        public async Task<IActionResult> DeleteRequest(int id)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized("User ID not found.");

            var request = await _context.Requests.FindAsync(id);
            if (request == null) return NotFound("Request not found.");

            if (request.UserId != userId.Value)
                return Forbid("You can only delete your own requests.");

            if (request.Status != RequestStatus.Pending && request.Status != RequestStatus.Rejected)
                return BadRequest("Cannot delete a request that has already been Approved. Please contact HR to cancel approved requests.");

            _context.Requests.Remove(request);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Request deleted successfully." });
        }


        // ==========================================
        //  Payroll (Mock/Basic Implementation)
        // ==========================================

        [HttpGet("GetPayrollMonths")]
        public IActionResult GetPayrollMonths()
        {
            // Generate last 6 months dynamically in yyyy-MM string format
            var months = new List<string>();
            var today = DateTime.Today;
            for (int i = 0; i < 6; i++)
            {
                months.Add(today.AddMonths(-i).ToString("yyyy-MM"));
            }
            return Ok(months);
        }

        [HttpGet("GetPayroll")]
        public async Task<IActionResult> GetPayroll(string month)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            // Parse Month "yyyy-MM"
            DateTime targetDate;
            if (!DateTime.TryParse($"{month}-01", out targetDate))
            {
                targetDate = DateTime.Today; // Fallback
            }

            var startOfMonth = new DateTime(targetDate.Year, targetDate.Month, 1);
            var endOfMonth = startOfMonth.AddMonths(1).AddDays(-1);

            // Start matching HRController Logic
            
            // Check for Salary History first (Approved)
            var history = await _context.SalaryHistories
                .FirstOrDefaultAsync(sh => sh.UserId == userId.Value && sh.Month == startOfMonth);

            if (history != null) 
            {
                // Return Historical Snapshot
                 var items = new List<object>
                {
                    new { Description = "الراتب الأساسي", Amount = history.BaseSalary }
                };

                if (history.OvertimeHours > 0)
                     items.Add(new { Description = $"ساعات إضافي ({history.OvertimeHours} ساعة)", Amount = Math.Round((decimal)history.OvertimeHours * (history.BaseSalary / 240m) * 1.25m, 2) }); // Or store OvertimeAmount directly in DB to be precise
                
                if (history.LateHours > 0)
                     items.Add(new { Description = $"خصم تأخير ({history.LateHours} ساعة)", Amount = -Math.Round((decimal)history.LateHours * (history.BaseSalary / 240m), 2) });
                
                if (history.UnpaidDays > 0)
                     items.Add(new { Description = $"خصم غياب ({history.UnpaidDays} يوم)", Amount = -Math.Round((decimal)history.UnpaidDays * (history.BaseSalary / 30m), 2) });

                // SS
                items.Add(new { Description = "ضمان اجتماعي (7.5%)", Amount = -history.SocialSecurityAmount });

                if (history.AdvanceDeduction > 0)
                     items.Add(new { Description = "سلف مالية", Amount = -history.AdvanceDeduction });

                if (history.InsuranceAmount > 0)
                     items.Add(new { Description = "اقتطاع تأمين", Amount = -history.InsuranceAmount });

                // Custom Adjustments from JSON
                if (!string.IsNullOrEmpty(history.CustomAdjustmentsJson))
                {
                    try 
                    {
                        using (var doc = System.Text.Json.JsonDocument.Parse(history.CustomAdjustmentsJson))
                        {
                            foreach (var element in doc.RootElement.EnumerateArray())
                            {
                                string desc = "تعديل إضافي";
                                if (element.TryGetProperty("description", out var descProp)) desc = descProp.GetString() ?? desc;

                                decimal amt = 0;
                                if (element.TryGetProperty("amount", out var amtProp))
                                {
                                     if (amtProp.ValueKind == System.Text.Json.JsonValueKind.Number) amt = amtProp.GetDecimal();
                                     else decimal.TryParse(amtProp.ToString(), out amt);
                                }
                                
                                items.Add(new { Description = desc, Amount = amt });
                            }
                        }
                    } catch {}
                }

                return Ok(items);
            }

            // If not found, return empty list (Strict Mode: Only show approved slips)
            return Ok(new List<object>());
        }

        //function to get current user id
        // REMOVED: GetCurrentUserId is now in BaseApiController
    }
}