using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.DTOs;
using YousefZuaianatAPI.Models;
using YousefZuaianatAPI.Models.Enum;
using YousefZuaianatAPI.Services; // Added
using System.Security.Claims;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ManagerController : BaseApiController
    {
        private readonly ApplicationDbContext _context;
        private readonly IRequestService _requestService;
        private readonly INotificationService _notificationService; // Added

        public ManagerController(ApplicationDbContext context, IRequestService requestService, INotificationService notificationService)
        {
            _context = context;
            _requestService = requestService;
            _notificationService = notificationService; // Added
        }

        // ... [Keep GetCurrentManagerAsync] ...

        // ... [Keep AssignTask, GetRejectedTasks, GetMyEmployees, GetPendingLeaveRequests, GetEmployeeLeaveBalances] ...

        // Skipping directly to RespondToLeaveRequest replacement:

        [HttpPost("RespondToLeaveRequest")]
        public async Task<IActionResult> RespondToLeaveRequest([FromBody] RequestResponseDto dto)
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            // Service call handles logic
            var result = await _requestService.ProcessRequestChange(
                dto.RequestId,
                dto.IsApproved,
                dto.RejectionReason,
                manager.Id,
                nameof(Role.DepartmentManager)); // Or pas Role enum if modified service

            if (!result.Success)
            {
                return BadRequest(result.Message);
            }

            return Ok(new { Message = result.Message });
        }

        // ==========================================
        // Helper to get current Manager ID
        // ==========================================
        //function to get current manager id
        private async Task<User?> GetCurrentManagerAsync()
        {
            var userId = CurrentUserId;
            // Temporary fallback for dev/testing if no auth
            if (userId == null) return await _context.Users.FirstOrDefaultAsync(u => u.Role == Role.DepartmentManager);

            return await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && u.Role == Role.DepartmentManager);
        }

        // ==========================================
        // 1. Assign Tasks to Employees
        // ==========================================
        [HttpPost("AssignTask")]
        public async Task<IActionResult> AssignTask([FromBody] AssignTaskDto dto)
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            // Verify the employee exists and belongs to the manager's department
            var employee = await _context.Users.FirstOrDefaultAsync(u => u.Id == dto.EmployeeId);
            if (employee == null) return NotFound("Employee not found.");

            // Strict check: Manager can only assign tasks to their own direct reports or department members
            // Assuming ManagerId link or DepartmentId link.
            // Option A: Check if employee.ManagerId == manager.Id
            // Option B: Check if employee.DepartmentId == manager.DepartmentId

            // Let's use DepartmentId check for broader scope within department
            if (employee.DepartmentId != manager.DepartmentId)
            {
                return BadRequest("You can only assign tasks to employees within your department.");
            }

            var task = new UserTask
            {
                UserId = dto.EmployeeId,
                Title = dto.Title, // Assign Title from DTO
                Description = dto.Description,
                DueDate = dto.DueDate,
                Status = YousefZuaianatAPI.Models.Enum.TaskStatus.Pending
            };

            _context.UserTasks.Add(task);
            await _context.SaveChangesAsync();

            // Notify the employee
            await _notificationService.CreateNotification(
                task.UserId,
                "مهمة جديدة",
                $"تم تعيين مهمة جديدة لك: {task.Description}",
                "Task",
                task.Id.ToString());

            return Ok(new { Message = "Task assigned successfully", TaskId = task.Id });
        }


        [HttpGet("GetRejectedTasks")]
        public async Task<IActionResult> GetRejectedTasks()
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            var tasks = await _context.UserTasks
                .Include(t => t.User)
                .Where(t => t.User.DepartmentId == manager.DepartmentId &&
                            t.Status == YousefZuaianatAPI.Models.Enum.TaskStatus.Rejected &&
                            !t.IsDeletedByManager)
                .Select(t => new
                {
                    t.Id,
                    t.Title,
                    EmployeeName = t.User.Name,
                    t.Description,
                    t.RejectionReason,
                    t.DueDate
                })
                .ToListAsync();

            return Ok(tasks);
        }

        [HttpGet("GetCompletedTasks")]
        public async Task<IActionResult> GetCompletedTasks()
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            var tasks = await _context.UserTasks
                .Include(t => t.User)
                .Where(t => t.User.DepartmentId == manager.DepartmentId &&
                            t.Status == YousefZuaianatAPI.Models.Enum.TaskStatus.Completed &&
                            !t.IsDeletedByManager)
                .Select(t => new
                {
                    t.Id,
                    t.Title,
                    EmployeeName = t.User.Name,
                    t.Description,
                    t.DueDate
                })
                .ToListAsync();

            return Ok(tasks);
        }

       [HttpGet("GetIssuedTasks")]
        public async Task<IActionResult> GetIssuedTasks()
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            // Get all tasks issued to employees in this department (regardless of status, or maybe specific ones?)
            // User asked for "Issued Tasks". This usually implies a history.
            var tasks = await _context.UserTasks
                .Include(t => t.User)
                .Where(t => t.User.DepartmentId == manager.DepartmentId && 
                            !t.IsDeletedByManager &&
                            t.Status != YousefZuaianatAPI.Models.Enum.TaskStatus.Completed) // Exclude completed tasks
                .OrderByDescending(t => t.DueDate)
                .Select(t => new
                {
                    t.Id,
                    t.Title,
                    EmployeeName = t.User.Name,
                    t.Description,
                    t.DueDate,
                    Status = t.Status.ToString(),
                    StatusId = (int)t.Status
                })
                .ToListAsync();

            return Ok(tasks);
        }

        // ==========================================
        // 2. View Employees in Department
        // ==========================================
        [HttpGet("GetMyEmployees")]
        public async Task<IActionResult> GetMyEmployees()
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            var employees = await _context.Users
                .Where(u => u.DepartmentId == manager.DepartmentId && u.Role == Role.Employee)
                .Select(u => new
                {
                    u.Id,
                    u.Name,
                    u.Email,
                })
                .ToListAsync();

            return Ok(employees);
        }

        // ==========================================
        // 3. Manage Leave Requests (Approve/Reject)
        // ==========================================

        // Get Pending Requests (Leave, Overtime, Sick, EarlyDeparture)
        [HttpGet("GetPendingLeaveRequests")]
        public async Task<IActionResult> GetPendingLeaveRequests()
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            var requests = await _context.Requests
                .Include(r => r.User)
                .Where(r =>
                    (r.RequestType == RequestType.AnnualLeave ||
                     r.RequestType == RequestType.Overtime ||
                     r.RequestType == RequestType.SickLeave ||
                     r.RequestType == RequestType.EarlyDeparture ||
                     r.RequestType == RequestType.UnpaidLeave) &&
                    r.Status == RequestStatus.Pending &&
                    r.User.DepartmentId == manager.DepartmentId &&
                    r.UserId != manager.Id // Exclude the manager's own requests
                )
                .Select(r => new PendingRequestDto
                {
                    Id = r.Id,
                    UserId = r.UserId,
                    UserName = r.User.Name,
                    Description = r.Description,
                    RequestType = r.RequestType,
                    SubmittedAt = r.SubmittedAt,
                    Amount = r.Amount,
                    StartDate = r.StartDate,
                    EndDate = r.EndDate
                })
                .ToListAsync();

            return Ok(requests);
        }




        [HttpGet("GetEmployeeLeaveBalances/{employeeId}")]
        public async Task<IActionResult> GetEmployeeLeaveBalances(int employeeId)
        {
            var manager = await GetCurrentManagerAsync();
            if (manager == null) return Unauthorized("Manager not found or not authenticated.");

            var employee = await _context.Users.FindAsync(employeeId);
            if (employee == null) return NotFound("Employee not found.");

            if (employee.DepartmentId != manager.DepartmentId)
            {
                return Forbid("You can only view balances for employees in your department.");
            }

            var balances = await _context.LeaveBalances
                .Where(lb => lb.UserId == employeeId)
                .ToListAsync();

            var result = new List<object>();

            // Annual Leave
            var annual = balances.FirstOrDefault(b => b.LeaveType == "Annual");
            result.Add(new
            {
                LeaveType = "Annual",
                Total = annual?.Total ?? 14,
                Remaining = annual?.Remaining ?? 14,
                Used = (annual?.Total ?? 14) - (annual?.Remaining ?? 14)
            });

            // Sick Leave
            var sick = balances.FirstOrDefault(b => b.LeaveType == "Sick");
            result.Add(new
            {
                LeaveType = "Sick",
                Total = sick?.Total ?? 14,
                Remaining = sick?.Remaining ?? 14,
                Used = (sick?.Total ?? 14) - (sick?.Remaining ?? 14)
            });

            // Maternity Leave (70 days for females)
            var maternityRequests = await _context.Requests
                .Where(r => r.UserId == employeeId &&
                            r.RequestType == RequestType.MaternityLeave &&
                            r.Status == RequestStatus.Approved)
                .SumAsync(r => r.Amount ?? 0);
            result.Add(new
            {
                LeaveType = "Maternity",
                Total = 70,
                Remaining = 70 - (int)maternityRequests,
                Used = (int)maternityRequests
            });

            // Paternity Leave (3 days)
            var paternityRequests = await _context.Requests
                .Where(r => r.UserId == employeeId &&
                            r.RequestType == RequestType.PaternityLeave &&
                            r.Status == RequestStatus.Approved)
                .SumAsync(r => r.Amount ?? 0);
            result.Add(new
            {
                LeaveType = "Paternity",
                Total = 3,
                Remaining = 3 - (int)paternityRequests,
                Used = (int)paternityRequests
            });

            // Unpaid Leave (From User Accumulator)
            int maxUnpaid = 10;
            result.Add(new
            {
                LeaveType = "Unpaid",
                Total = maxUnpaid,
                Remaining = maxUnpaid - employee.UnpaidLeaveDays,
                Used = employee.UnpaidLeaveDays
            });

            // Overtime (From User Accumulator)
            result.Add(new
            {
                LeaveType = "Overtime",
                Total = employee.OvertimeHours,
                Remaining = employee.OvertimeHours,
                Used = 0
            });

            // Late Hours (From User Accumulator)
            result.Add(new
            {
                LeaveType = "LateHours",
                Total = Math.Round(employee.DelayHours, 2),
                Remaining = 0,
                Used = Math.Round(employee.DelayHours, 2)
            });

            // Monthly Work Hours (Calculated from Attendance for current month)
            var now = DateTime.UtcNow;
            var monthlyHours = await _context.Attendances
                .Where(a => a.UserId == employeeId && a.Date.Year == now.Year && a.Date.Month == now.Month)
                .SumAsync(a => a.WorkHours ?? 0);
            
            result.Add(new
            {
                LeaveType = "MonthlyHours",
                Total = monthlyHours,
                Remaining = 0,
                Used = monthlyHours
            });

            return Ok(result);
        }

        /// <summary>
        /// Deletes a task assigned by the manager.
        /// - Hard delete if task is not completed (Status != Completed)
        /// - Soft delete if task is completed (sets IsDeletedByManager = true)
        /// </summary>
        [HttpDelete("DeleteTask/{taskId}")]
        public async Task<IActionResult> DeleteTask(int taskId)
        {
            var managerId = CurrentUserId;
            if (managerId == null) return Unauthorized("Manager ID not found.");

            var task = await _context.UserTasks
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.Id == taskId);
                
            if (task == null) return NotFound("Task not found.");

            // Verify that the task belongs to an employee under this manager
            if (task.User == null || task.User.ManagerId != managerId.Value)
            {
                return Forbid("You can only delete tasks assigned to your employees.");
            }

            // Check if task is completed
            if (task.Status == Models.Enum.TaskStatus.Completed)
            {
                // Soft delete - keep for employee, hide from manager
                task.IsDeletedByManager = true;
                _context.UserTasks.Update(task);
            }
            else
            {
                // Hard delete - remove completely
                _context.UserTasks.Remove(task);
            }

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Task deleted successfully." });
        }
    }
}
