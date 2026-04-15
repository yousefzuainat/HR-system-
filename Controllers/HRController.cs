using Microsoft.AspNetCore.Mvc;
using YousefZuaianatAPI.Services;
using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.DTOs;
using YousefZuaianatAPI.Models;
using YousefZuaianatAPI.Models.Enum;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace YousefZuaianatAPI.Controllers
{

    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "HR, admin")]

    public class HRController : BaseApiController
    {
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _emailService;
        private readonly IRequestService _requestService; // Inject Service

        public HRController(ApplicationDbContext context, IEmailService emailService, IRequestService requestService)
        {
            _context = context;
            _emailService = emailService;
            _requestService = requestService;
        }

        // ... [Skip other methods] ...

        [HttpPost("RespondToRequest")]
        public async Task<IActionResult> RespondToRequest([FromBody] RequestResponseDto dto)
        {
            // Determine appropriate HR ID
            var hrId = CurrentUserId ?? 1;

            var result = await _requestService.ProcessRequestChange(
                dto.RequestId,
                dto.IsApproved,
                dto.RejectionReason,
                hrId,
                nameof(Role.HR));

            if (!result.Success)
            {
                if (result.Message == "Request not found.") return NotFound(result.Message);
                return BadRequest(result.Message);
            }

            return Ok(new { Message = result.Message });
        }

        /// <summary>
        /// Get pending requests from Department Managers (for HR approval)
        /// </summary>
        [HttpGet("GetPendingManagerRequests")]
        public async Task<IActionResult> GetPendingManagerRequests()
        {
            var currentUserId = CurrentUserId;
            var currentUser = await _context.Users.FindAsync(currentUserId);
            int? companyId = currentUser?.CompanyId ?? currentUserId;

            // Get all pending requests where the requester is a Department Manager AND in same company
            var requests = await _context.Requests
                .Include(r => r.User)
                .Where(r => r.User.Role == Role.DepartmentManager &&
                            r.Status == RequestStatus.Pending &&
                            r.User.CompanyId == companyId)
                .Select(r => new PendingRequestDto
                {
                    Id = r.Id,
                    UserId = r.UserId,
                    UserName = r.User.Name,
                    Description = r.Description,
                    RequestType = r.RequestType,
                    Status = r.Status,
                    SubmittedAt = r.SubmittedAt,
                    Amount = r.Amount,
                    StartDate = r.StartDate,
                    EndDate = r.EndDate
                })
                .ToListAsync();

            return Ok(requests);
        }

        // ==========================================
        // Employee Management
        // ==========================================

        /// <summary>
        /// Creates a new Employee and assigns them to a Manager's Department.
        /// </summary>
        /// <param name="dto">Data Transfer Object containing employee details and manager ID.</param>
        /// <returns>Result of the creation process.</returns>
        /// <summary>
        /// Creates a new Employee and assigns them to a Manager's Department.
        /// </summary>
        /// <param name="dto">Data Transfer Object containing employee details and manager ID.</param>
        /// <returns>Result of the creation process.</returns>
        [HttpPost("CreateEmployee")]
        public async Task<IActionResult> CreateEmployee([FromBody] CreateUserDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var currentUserId = CurrentUserId;
            var currentUser = await _context.Users.FindAsync(currentUserId);
            int? companyId = currentUser?.CompanyId ?? currentUserId;

            // 1. Verify that the specified Manager exists
            var manager = await _context.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Id == dto.DirectManagerId); // Used DirectManagerId

            if (manager == null)
            {
                return NotFound("Manager (Department Head) not found.");
            }

            // 2. Find the department managed by this manager
            var department = await _context.Departments.FirstOrDefaultAsync(d => d.ManagerId == manager.Id);

            if (department == null)
            {
                return BadRequest("The specified user is not managing any department.");
            }

            // 3. Create the Employee User object
            var employee = new User
            {
                Name = dto.Name,
                Email = dto.Email,
                Role = Role.Employee,
                ManagerId = manager.Id, // Assign direct manager
                DepartmentId = department.Id, // Assign to manager's department
                Salary = dto.Salary, // Added Salary support if sent
                CompanyId = companyId, // Assign CompanyId
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            // Hash the password
            employee.PasswordHash = new PasswordHasher<User>().HashPassword(employee, dto.Password);

            _context.Users.Add(employee);
            await _context.SaveChangesAsync();

            // =======================
            // AUTO-CREATE CHAT ROOMS
            // =======================
            
            // 1. Create or add to Department Group Chat
            var departmentGroupChat = await _context.ChatRooms
                .FirstOrDefaultAsync(r => r.DepartmentId == department.Id && 
                                          r.RoomType == RoomType.DepartmentGroupChat);

            if (departmentGroupChat == null)
            {
                // Create new department group chat
                departmentGroupChat = new ChatRoom
                {
                    Name = $"مجموعة {department.Name}",
                    RoomType = RoomType.DepartmentGroupChat,
                    DepartmentId = department.Id,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.ChatRooms.Add(departmentGroupChat);
                await _context.SaveChangesAsync();
            }

            // Add employee to department group chat
            _context.ChatParticipants.Add(new ChatParticipant
            {
                ChatRoomId = departmentGroupChat.Id,
                UserId = employee.Id
            });

            // 2. Create individual chats with all HR users in the same company
            var hrUsers = await _context.Users
                .Where(u => u.Role == Role.HR && u.CompanyId == companyId)
                .ToListAsync();

            foreach (var hrUser in hrUsers)
            {
                // Check if chat already exists between this HR and employee
                var existingChat = await _context.ChatRooms
                    .Include(r => r.Participants)
                    .Where(r => r.RoomType == RoomType.HRChat)
                    .Where(r => r.Participants.Any(p => p.UserId == hrUser.Id) &&
                                r.Participants.Any(p => p.UserId == employee.Id))
                    .FirstOrDefaultAsync();

                if (existingChat == null)
                {
                    // Create new HR-Employee chat
                    var hrChatRoom = new ChatRoom
                    {
                        Name = $"{hrUser.Name} - {employee.Name}",
                        RoomType = RoomType.HRChat,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.ChatRooms.Add(hrChatRoom);
                    await _context.SaveChangesAsync();

                    // Add both participants
                    _context.ChatParticipants.AddRange(
                        new ChatParticipant { ChatRoomId = hrChatRoom.Id, UserId = hrUser.Id },
                        new ChatParticipant { ChatRoomId = hrChatRoom.Id, UserId = employee.Id }
                    );
                }
            }

            await _context.SaveChangesAsync();

            // =======================
            // Send Email to New Employee
            // =======================
            string emailBody = $@"
  <h2>Welcome {employee.Name}</h2>
  <p>Your account has been created successfully.</p>
  <p><b>Role:</b> Employee</p>
  <p><b>Email:</b> {employee.Email}</p>
  <p><b>Password:</b> {dto.Password}</p>
  <p>Please login and change your password immediately.</p>";

            try
            {
                await _emailService.SendEmailAsync(
                    employee.Email,
                    "Your Account Credentials",
                    emailBody
                );
            }
            catch (Exception)
            {
                // Log error but assume success for user creation
                // return Ok(new { Message = "Employee created, but email failed", Error = ex.Message });
            }

            return Ok(new { Message = "Employee created successfully", EmployeeId = employee.Id });
        }



        /// <summary>
        /// Retrieves a list of all users in the system.
        /// </summary>
        /// <returns>List of Users.</returns>
        [HttpGet("GetAllUser")]
        public async Task<IActionResult> GetAllUser()
        {
            var currentUserId = CurrentUserId;
            var currentUser = await _context.Users.FindAsync(currentUserId);
            
            // If user has no CompanyId, use their own ID as the company identifier
            int? companyId = currentUser?.CompanyId ?? currentUserId;

            var users = await _context.Users
                .Where(u => u.CompanyId == companyId)
                .Select(u => new { 
                    u.Id, 
                    u.Name, 
                    u.Email, 
                    u.Role,
                    roleName = u.Role.ToString(),
                    u.ManagerId, 
                    u.DepartmentId, 
                    u.Salary 
                })
                .ToListAsync();
            return Ok(users);
        }

        /// <summary>
        /// Retrieves a list of Department Managers to populate dropdowns.
        /// Returns ManagerId and specific formatted Name for display.
        /// </summary>
        [HttpGet("GetDepartmentManagers")]
        public async Task<IActionResult> GetDepartmentManagers()
        {
            var currentUserId = CurrentUserId;
            var currentUser = await _context.Users.FindAsync(currentUserId);
            
            // Use userId as fallback if CompanyId is null
            int? companyId = currentUser?.CompanyId ?? currentUserId;

            var managers = await _context.Users
                .Where(u => u.Role == Role.DepartmentManager && u.CompanyId == companyId)
                .Include(u => u.Department)
                .Select(u => new
                {
                    Id = u.Id,
                    Name = u.Department != null
                        ? $"{u.Department.Name} ({u.Name})"
                        : $"{u.Name} (No Dept)"
                })
                .ToListAsync();
            return Ok(managers);
        }

        /// <summary>
        /// Updates an existing Employee's details. Password update is optional.
        /// </summary>
        /// <param name="id">ID of the employee to update.</param>
        /// <param name="dto">Updated details.</param>
        /// <returns>Success message.</returns>
        [HttpPut("updateEmployee/{id}")]
        public async Task<IActionResult> UpdateEmployee(int id, [FromBody] UpdateEmployeeDto dto)
        {
            var employee = await _context.Users.FindAsync(id);
            if (employee == null)
            {
                return NotFound("Employee not found!!");
            }

            bool credentialsChanged = false;
            string newPassword = "";

            if (!string.IsNullOrWhiteSpace(dto.Name)) employee.Name = dto.Name;
            
            if (!string.IsNullOrWhiteSpace(dto.Email) && dto.Email != employee.Email) 
            {
                employee.Email = dto.Email;
                credentialsChanged = true;
            }

            // Only update password if a new one is provided
            if (!string.IsNullOrEmpty(dto.Password))
            {
                employee.PasswordHash = new PasswordHasher<User>().HashPassword(employee, dto.Password);
                newPassword = dto.Password;
                credentialsChanged = true;
            }

            // Update Salary if provided
            if (dto.Salary.HasValue)
            {
                employee.Salary = dto.Salary.Value;
            }

            // Optional: Reassign to another Manager/Department
            if (dto.ManagerId.HasValue)
            {
                var manager = await _context.Users.Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == dto.ManagerId);
                if (manager == null) return BadRequest("Manager not found");

                var department = await _context.Departments.FirstOrDefaultAsync(d => d.ManagerId == manager.Id);
                if (department == null) return BadRequest("Manager does not have a department");

                employee.ManagerId = manager.Id;
                employee.DepartmentId = department.Id;
            }

            employee.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            
            // Send Email if credentials changed
            if (credentialsChanged)
            {
                string emailBody = $@"
      <h2>Account Update Notification</h2>
      <p>Your account details have been updated by HR.</p>
      <p><b>Name:</b> {employee.Name}</p>
      <p><b>Email:</b> {employee.Email}</p>
      {(string.IsNullOrEmpty(newPassword) ? "<p><b>Password:</b> <i>Unchanged</i></p>" : $"<p><b>New Password:</b> {newPassword}</p>")}
      <p>Please login with these credentials.</p>";

                try
                {
                    await _emailService.SendEmailAsync(employee.Email, "Account Details Updated", emailBody);
                }
                catch (Exception){}
            }

            return Ok("Employee updated successfully");
        }


        // ==========================================
        // Manager Management
        // ==========================================

        /// <summary>
        /// Creates a new Department Manager and their Department.
        /// </summary>
        /// <param name="dto">Details for the manager and the department.</param>
        /// <returns>Created Manager and Department IDs.</returns>
        [HttpPost("CreateManager")]
        public async Task<IActionResult> CreateManager([FromBody] CreateUserDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                // 1. Create the Manager User
                var manager = new User
                {
                    Name = dto.Name,
                    Email = dto.Email,
                    Role = Role.DepartmentManager,
                    CompanyId = _context.Users.Find(CurrentUserId)?.CompanyId ?? CurrentUserId, // Assign creator's CompanyId with fallback
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                // Hash
                manager.PasswordHash = new PasswordHasher<User>().HashPassword(manager, dto.Password);

                _context.Users.Add(manager);
                await _context.SaveChangesAsync();

                // 2. Create the Department and link it to the Manager
                var department = new Department
                {
                    Name = dto.DepartmentName!, // Might need validation if currently nullable in DTO but needed here
                    Description = dto.DepartmentDescription,
                    ManagerId = manager.Id,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.Departments.Add(department);
                await _context.SaveChangesAsync();

                // 3. Assign the Manager to the Department (as a member too) and set self as Manager
                manager.DepartmentId = department.Id;
                manager.ManagerId = manager.Id; // <--- Set User's ManagerId to themselves
                _context.Users.Update(manager);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                // =======================
                // Send Email to New Manager
                // =======================
                string emailBody = $@"
      <h2>Welcome {manager.Name}</h2>
      <p>Your account has been created successfully as a Department Manager.</p>
      <p><b>Department:</b> {department.Name}</p>
      <p><b>Email:</b> {manager.Email}</p>
      <p><b>Password:</b> {dto.Password}</p>
      <p>Please login and change your password immediately.</p>";

                try
                {
                    await _emailService.SendEmailAsync(
                        manager.Email,
                        "Your Manager Account Credentials",
                        emailBody
                    );
                }
                catch (Exception)
                {
                    // Ignore email errors
                }

                return Ok(new { Message = "Manager and Department created successfully", ManagerId = manager.Id, DepartmentId = department.Id });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        /// <summary>
        /// Deletes a User (Employee osr Manager) by ID.
        /// </summary>
        /// <param name="id">User ID.</param>
        /// <returns>Success message.</returns>
        [HttpDelete("DeleteUser/{id}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            var user = await _context.Users.Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == id);
            if (user == null)
            {
                return NotFound("User not found!!");
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Delete Related Data (Requests, Tasks, Balances)
                var requests = _context.Requests.Where(r => r.UserId == id);
                _context.Requests.RemoveRange(requests);

                var tasks = _context.UserTasks.Where(t => t.UserId == id);
                _context.UserTasks.RemoveRange(tasks);

                var balances = _context.LeaveBalances.Where(lb => lb.UserId == id);
                _context.LeaveBalances.RemoveRange(balances);

                var attendances = _context.Attendances.Where(a => a.UserId == id);
                _context.Attendances.RemoveRange(attendances);

                var salarySlips = _context.SalarySlips.Where(s => s.UserId == id);
                _context.SalarySlips.RemoveRange(salarySlips);

                var salaryHistories = _context.SalaryHistories.Where(s => s.UserId == id);
                _context.SalaryHistories.RemoveRange(salaryHistories);

                var notifications = _context.Notifications.Where(n => n.UserId == id);
                _context.Notifications.RemoveRange(notifications);
                
                var devices = _context.UserDevices.Where(d => d.UserId == id);
                _context.UserDevices.RemoveRange(devices);

                var participations = _context.ChatParticipants.Where(cp => cp.UserId == id);
                _context.ChatParticipants.RemoveRange(participations);
                
                var messages = _context.ChatMessages.Where(m => m.SenderId == id);
                _context.ChatMessages.RemoveRange(messages);

                var chatRequests = _context.ChatRequests.Where(cr => cr.RequesterId == id || cr.TargetDepartmentHeadId == id || cr.RequesterDepartmentHeadId == id);
                _context.ChatRequests.RemoveRange(chatRequests);

                // 2. Unlink Employees managed by this user
                 var employeesManaged = _context.Users.Where(u => u.ManagerId == id);
                 foreach (var emp in employeesManaged)
                 {
                     emp.ManagerId = null; 
                 }

                // 3. Handle Department Logic (Circular Dependency)
                // If the user manages a department, delete that department as well
                var managedDepartment = await _context.Departments.FirstOrDefaultAsync(d => d.ManagerId == user.Id);
                if (managedDepartment != null)
                {
                    // Unlink other employees from this department
                    var employeesInDept = await _context.Users
                        .Where(u => u.DepartmentId == managedDepartment.Id && u.Id != user.Id)
                        .ToListAsync();

                    foreach (var emp in employeesInDept)
                    {
                        emp.DepartmentId = null;
                        if (emp.ManagerId == user.Id) emp.ManagerId = null;
                    }

                    // Break the manager's own link
                    user.DepartmentId = null;
                    if (user.ManagerId == id) user.ManagerId = null;

                    // Break dept link to manager
                    managedDepartment.ManagerId = null;
                    await _context.SaveChangesAsync(); // Apply unlinks

                    // Delete the department
                    _context.Departments.Remove(managedDepartment);
                }
                else
                {
                    // Basic unlink if no dept managed
                    user.DepartmentId = null;
                    if (user.ManagerId == id) user.ManagerId = null;
                    await _context.SaveChangesAsync();
                }

                // 4. Delete the user
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();
                
                await transaction.CommitAsync();
                return Ok(new { Message = "User (and related data/Department) deleted successfully" });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, $"Delete failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Updates a Manager's details. Password update is optional.
        /// </summary>
        /// <param name="id">Manager ID.</param>
        /// <param name="dto">Updated details.</param>
        /// <returns>Success message.</returns>
        [HttpPut("updateManager/{id}")]
        public async Task<IActionResult> UpdateManager(int id, [FromBody] UpdateManagerDto dto)
        {
            var manager = await _context.Users.FindAsync(id);
            if (manager == null)
            {
                return NotFound("Manager not found!!");
            }

            bool credentialsChanged = false;
            string newPassword = "";

            if (!string.IsNullOrWhiteSpace(dto.Name)) manager.Name = dto.Name;
            
            if (!string.IsNullOrWhiteSpace(dto.Email) && dto.Email != manager.Email) 
            {
                 manager.Email = dto.Email;
                 credentialsChanged = true;
            }

            // Optional: Change the department this manager is assigned to
            if (dto.DepartmentId.HasValue)
            {
                var dept = await _context.Departments.FindAsync(dto.DepartmentId.Value);
                if (dept == null)
                {
                    return BadRequest("Department not found");
                }
                manager.DepartmentId = dto.DepartmentId.Value;
            }

            // Optional: Update password if provided
            if (!string.IsNullOrEmpty(dto.Password))
            {
                manager.PasswordHash = new PasswordHasher<User>().HashPassword(manager, dto.Password);
                newPassword = dto.Password;
                credentialsChanged = true;
            }

            // Optional: Rename the department the manager belongs to
            if (!string.IsNullOrEmpty(dto.DepartmentName))
            {
                // Determine which department to rename: the newly assigned one or existing one
                var targetDeptId = dto.DepartmentId ?? manager.DepartmentId;

                if (targetDeptId.HasValue)
                {
                    var existingDept = await _context.Departments.FindAsync(targetDeptId.Value);
                    if (existingDept != null)
                    {
                        existingDept.Name = dto.DepartmentName;
                        // Since we are in the same context, this change will be saved on SaveChangesAsync
                    }
                }
            }

            manager.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            // Send Email if credentials changed
            if (credentialsChanged)
            {
                string emailBody = $@"
      <h2>Manager Account Update</h2>
      <p>Your account details have been updated by HR.</p>
      <p><b>Name:</b> {manager.Name}</p>
      <p><b>Email:</b> {manager.Email}</p>
      {(string.IsNullOrEmpty(newPassword) ? "<p><b>Password:</b> <i>Unchanged</i></p>" : $"<p><b>New Password:</b> {newPassword}</p>")}
      <p>Please login with these credentials.</p>";

                try
                {
                    await _emailService.SendEmailAsync(manager.Email, "Account Details Updated", emailBody);
                }
                catch (Exception){}
            }

            return Ok("Manager updated successfully");
        }

        // ==========================================
        // Request Management
        // ==========================================

        /// <summary>
        /// Retrieves pending requests ( Advances) for HR review.
        /// </summary>
        /// <returns>List of pending requests.</returns>
        /// <summary>
        /// Retrieves pending requests ( Advances) for HR review.
        /// </summary>
        /// <returns>List of pending requests.</returns>
        [HttpGet("GetPendingRequests")]
        public async Task<IActionResult> GetPendingRequests()
        {
            var currentUserId = CurrentUserId;
            var currentUser = await _context.Users.FindAsync(currentUserId);
            int? companyId = currentUser?.CompanyId ?? currentUserId;

            var requests = await _context.Requests
                .Include(r => r.User) // Need to include User to check CompanyId
                .Where(r => r.Status == RequestStatus.Pending && 
                            r.RequestType == RequestType.Advance &&
                            r.User.CompanyId == companyId)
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
                    SubmittedAt = r.SubmittedAt
                })
                .ToListAsync();

            return Ok(requests);
        }

        /// <summary>
        /// HR responds to a request by approving or rejecting it.
        /// </summary>
        /// <param name="dto">Action details (Approve/Reject).</param>
        /// <returns>Result of the action.</returns>



        [HttpGet("CreateDailyQRCode")]
        public IActionResult CreatingQRCode()
        {
            // Generate a unique token for today INCLUDING TIME
            // Format: "YousefZuaianat_Attendance_yyyyMMdd_HHmm"
            // Example: "YousefZuaianat_Attendance_20251210_0830"
            string dateTimePart = DateTime.UtcNow.ToString("yyyyMMdd_HHmm");
            string qrContent = $"YousefZuaianat_Attendance_{dateTimePart}";

            // Using QRCoder to generate PNG
            using (var qrGenerator = new QRCoder.QRCodeGenerator())
            {
                var qrCodeData = qrGenerator.CreateQrCode(qrContent, QRCoder.QRCodeGenerator.ECCLevel.Q);
                using (var qrCode = new QRCoder.PngByteQRCode(qrCodeData))
                {
                    var qrCodeImage = qrCode.GetGraphic(20);////(Pixels per
                    return File(qrCodeImage, "image/png"); // Returns the image directly
                }
            }
        }

        /// <summary>
        /// إضافة دالة جديدة InitializeDay يقوم الـ HR بضغطها صباحاً؛ وظيفتها إنشاء سجل "غائب" (Absent) لجميع الموظفين كحالة افتراضية.
        /// 
        /// </summary>
        [HttpPost("InitializeDailyAttendance")]
        public async Task<IActionResult> InitializeDailyAttendance()
        {
            DateTime today = DateTime.UtcNow.Date;
            var currentUserId = CurrentUserId;
            var currentUser = await _context.Users.FindAsync(currentUserId);
            int? companyId = currentUser?.CompanyId ?? currentUserId;

            // Get all user who don't have an attendance record for today yet, excluding HR
            var usersWithoutAttendance = await _context.Users
                .Where(u => u.Role != Role.HR &&
                            u.CompanyId == companyId && // Filter by Company
                            !_context.Attendances.Any(a => a.UserId == u.Id && a.Date == today))
                .ToListAsync();

            if (!usersWithoutAttendance.Any())
            {
                return Ok("Attendance already initialized for today or no users found.");
            }

            var absenteeRecords = new List<Attendance>();
            foreach (var user in usersWithoutAttendance)
            {
                absenteeRecords.Add(new Attendance
                {
                    UserId = user.Id,
                    Date = today,
                    Status = AttendanceStatus.Absent, // Default Absent
                                                      // CheckInTime is null, WorkHours is null
                });
            }

            _context.Attendances.AddRange(absenteeRecords);
            await _context.SaveChangesAsync();

            return Ok(new { Message = $"Initialized {absenteeRecords.Count} employees as Absent." });
        }

        // ==========================================
        //  Attendance Monitoring (View)
        // ==========================================
        [HttpGet("GetAttendanceLog")]
        public async Task<IActionResult> GetAttendanceLog()
        {
            try
            {
                var currentUserId = CurrentUserId;
                var currentUser = await _context.Users.FindAsync(currentUserId);
                int? companyId = currentUser?.CompanyId ?? currentUserId;

                // 1. Fetch raw data from DB (EF Core)
                var rawRecords = await _context.Attendances
                    .Include(a => a.User)
                    .Where(a => a.User.CompanyId == companyId) // Filter by Company
                    .OrderByDescending(a => a.Date)
                    .ToListAsync();

                // 2. Format in Memory
                var records = rawRecords.Select(a => new
                {
                    a.Id,
                    EmployeeId = a.UserId,
                    EmployeeName = a.User != null ? a.User.Name : "Unknown",
                    Date = a.Date.ToString("yyyy-MM-dd"),
                    // Format TimeSpan safely
                    CheckInTime = a.CheckInTime != null && a.CheckInTime.Value.TotalHours >= 0 
                        ? DateTime.Today.Add(a.CheckInTime.Value).ToString("hh:mm tt") 
                        : "-",
                    CheckOutTime = a.CheckOutTime != null && a.CheckOutTime.Value.TotalHours >= 0
                        ? DateTime.Today.Add(a.CheckOutTime.Value).ToString("hh:mm tt") 
                        : "-",
                    Status = GetArabicStatus(a.Status),
                    WorkHours = a.WorkHours != null ? a.WorkHours.Value.ToString("F2") : "0.00"
                });

                return Ok(records);
            }
            catch (Exception ex)
            {
                // Return the specific error to help debugging
                return StatusCode(500, new { Error = "Internal Server Error", Details = ex.ToString() });
            }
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

        [HttpGet("GetEmployeeLeaveBalances/{employeeId}")]
        public async Task<IActionResult> GetEmployeeLeaveBalances(int employeeId)
        {
            var employee = await _context.Users.FindAsync(employeeId);
            if (employee == null) return NotFound("Employee not found.");

            var balances = await _context.LeaveBalances
                .Where(lb => lb.UserId == employeeId)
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
                Remaining = 70 - (decimal)maternityRequests,
                Used = (decimal)maternityRequests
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
                Remaining = 3 - (decimal)paternityRequests,
                Used = (decimal)paternityRequests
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

        // ==========================================
        //  Employee Salary Data for HR Approval
        // ==========================================

        [HttpGet("GetEmployeeSalaryData/{employeeId}")]
        [Authorize(Roles = "HR,admin")]
        public async Task<IActionResult> GetEmployeeSalaryData(int employeeId)
        {
            var user = await _context.Users.FindAsync(employeeId);
            if (user == null) return NotFound("Employee not found.");

            // Calculate Monthly Work Hours (current month)
            var now = DateTime.UtcNow.AddHours(3); // Jordan Time
            var monthlyHours = await _context.Attendances
                .Where(a => a.UserId == employeeId && a.Date.Year == now.Year && a.Date.Month == now.Month)
                .SumAsync(a => a.WorkHours ?? 0);

            return Ok(new
            {
                EmployeeId = user.Id,
                Name = user.Name,
                BaseSalary = user.Salary,
                MonthlyHours = monthlyHours,
                DelayHours = user.DelayHours,
                UnpaidDays = user.UnpaidLeaveDays,
                OvertimeHours = user.OvertimeHours,
                Advances = user.Deductions
            });
        }

        // ==========================================
        //  Salary Calculation (On-Demand)
        // ==========================================

        [HttpGet("GetSalaryReview")]
        public async Task<IActionResult> GetSalaryReview(
            int employeeId,
            double lateHours = 0,
            double unpaidDays = 0,
            double overtimeHours = 0,
            decimal insuranceAmount = 0,
            decimal advanceDeduction = 0,
            decimal otherDeductions = 0,
            decimal otherAllocations = 0)
        {
            var user = await _context.Users.FindAsync(employeeId);
            if (user == null) return NotFound("Employee not found.");

            // 1. Base Salary
            decimal baseSalary = user.Salary;

            // 2. Hourly Rate (Assuming 30 days * 8 hours = 240 hours)
            decimal hourlyRate = baseSalary / 240m;
            // Daily Rate (Assuming 30 days)
            decimal dailyRate = baseSalary / 30m;

            // 3. Late Hours Deduction (Use Parameter mostly, but default to accumulated if param is 0)
            double actualLate = lateHours > 0 ? lateHours : user.DelayHours;
            decimal lateDeduction = (decimal)actualLate * hourlyRate;

            // 4. Unpaid Days Deduction
            double actualUnpaid = unpaidDays > 0 ? unpaidDays : user.UnpaidLeaveDays;
            decimal unpaidDeduction = (decimal)actualUnpaid * dailyRate;

            // 5. Overtime Addition (1.25x Rate)
            double actualOvertime = overtimeHours > 0 ? overtimeHours : user.OvertimeHours;
            decimal overtimeAmount = (decimal)actualOvertime * hourlyRate * 1.25m;

             // 6. Deductions (Advances) - Uses User.Deductions if param 0
            decimal actualAdvance = advanceDeduction > 0 ? advanceDeduction : user.Deductions;

            // 7. Social Security (Fixed 7.5%)
            decimal socialSecurity = baseSalary * 0.075m;

            // 8. Total Net Calculation
            // Net = Base + Overtime + OtherAllocations - (Late + Unpaid + Insurance + SS + Advance + OtherDeductions)
            decimal netSalary = baseSalary
                                + overtimeAmount
                                + otherAllocations
                                - lateDeduction
                                - unpaidDeduction
                                - insuranceAmount
                                - socialSecurity
                                - actualAdvance
                                - otherDeductions;

            // Round to 2 decimal places
            netSalary = Math.Round(netSalary, 2);

            return Ok(new
            {
                EmployeeId = user.Id,
                Name = user.Name,
                BaseSalary = baseSalary,
                HourlyRate = Math.Round(hourlyRate, 2),
                Calculations = new
                {
                    LateDeduction = Math.Round(lateDeduction, 2),
                    UnpaidDeduction = Math.Round(unpaidDeduction, 2),
                    OvertimeAmount = Math.Round(overtimeAmount, 2),
                    SocialSecurity = Math.Round(socialSecurity, 2),
                    Insurance = insuranceAmount,
                    Advance = actualAdvance
                },
                NetSalary = netSalary,
                // Return stats to show used values
                UsedStats = new {
                    LateHours = actualLate,
                    UnpaidDays = actualUnpaid,
                    OvertimeHours = actualOvertime,
                    Advances = actualAdvance
                }
            });
        }

        [HttpPost("ApproveSalary")]
        public async Task<IActionResult> ApproveSalary([FromBody] SalaryApprovalDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var user = await _context.Users.FindAsync(dto.EmployeeId);
            if (user == null) return NotFound("Employee not found.");

            // Parse Month
            DateTime monthDate;
            if (!DateTime.TryParse(dto.Month, out monthDate))
            {
                // Try format "MonthName yyyy"
                if (!DateTime.TryParseExact(dto.Month, "MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out monthDate))
                {
                     // Fallback to current month if parsing fails, or return Error
                     monthDate = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
                }
            }
            // Ensure 1st of month
            monthDate = new DateTime(monthDate.Year, monthDate.Month, 1);

            // --- Calculate Net for Snapshot ---
            decimal baseSalary = user.Salary;
            decimal hourlyRate = baseSalary / 240m;
            decimal dailyRate = baseSalary / 30m;

            decimal lateDeduction = (decimal)dto.LateHours * hourlyRate;
            decimal unpaidDeduction = (decimal)dto.UnpaidDays * dailyRate;
            decimal overtimeAmount = (decimal)dto.OvertimeHours * hourlyRate * 1.25m;
            decimal socialSecurity = baseSalary * 0.075m;

             // Calculate Custom Allocations/Deductions from JSON
            decimal otherAllocations = 0;
            decimal otherDeductions = 0;
            
            // We serialize the list back to string for storage
            string customAdjustmentsJson = System.Text.Json.JsonSerializer.Serialize(dto.CustomAdjustments);

            // Iterate manually to sum up (assuming dynamic/object structure)
            // Ideally we'd map to a class, but using JObject/JsonElement is fine
            try 
            {
                using (var doc = System.Text.Json.JsonDocument.Parse(customAdjustmentsJson))
                {
                    foreach (var element in doc.RootElement.EnumerateArray())
                    {
                        if (element.TryGetProperty("amount", out var amtProp))
                        {
                            decimal amt = 0;
                            if (amtProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                                amt = amtProp.GetDecimal();
                            else if(decimal.TryParse(amtProp.ToString(), out var parsedAmt))
                                amt = parsedAmt;

                            if (amt > 0) otherAllocations += amt;
                            else otherDeductions += Math.Abs(amt);
                        }
                    }
                }
            } 
            catch { /* Ignore parsing errors for sum */ }

            decimal net = baseSalary 
                        + overtimeAmount 
                        + otherAllocations
                        - lateDeduction 
                        - unpaidDeduction 
                        - dto.InsuranceAmount 
                        - socialSecurity 
                        - dto.AdvanceDeduction 
                        - otherDeductions;


            // --- Save History ---
            // Check if exists
            var existingHistory = await _context.SalaryHistories
                .FirstOrDefaultAsync(sh => sh.UserId == dto.EmployeeId && sh.Month == monthDate);

            if (existingHistory != null)
            {
                // Update
                existingHistory.BaseSalary = baseSalary;
                existingHistory.NetSalary = Math.Round(net, 2);
                existingHistory.LateHours = dto.LateHours;
                existingHistory.UnpaidDays = dto.UnpaidDays;
                existingHistory.OvertimeHours = dto.OvertimeHours;
                existingHistory.AdvanceDeduction = dto.AdvanceDeduction;
                existingHistory.InsuranceAmount = dto.InsuranceAmount;
                existingHistory.SocialSecurityAmount = Math.Round(socialSecurity, 2);
                existingHistory.CustomAdjustmentsJson = customAdjustmentsJson;
                existingHistory.ApprovedAt = DateTime.UtcNow;
            }
            else
            {
                // Create
                var history = new SalaryHistory
                {
                    UserId = dto.EmployeeId,
                    Month = monthDate,
                    BaseSalary = baseSalary,
                    NetSalary = Math.Round(net, 2),
                    LateHours = dto.LateHours,
                    UnpaidDays = dto.UnpaidDays,
                    OvertimeHours = dto.OvertimeHours,
                    AdvanceDeduction = dto.AdvanceDeduction,
                    InsuranceAmount = dto.InsuranceAmount,
                    SocialSecurityAmount = Math.Round(socialSecurity, 2),
                    CustomAdjustmentsJson = customAdjustmentsJson,
                    ApprovedAt = DateTime.UtcNow
                };
                _context.SalaryHistories.Add(history);
            }

            // 1. Reset all cumulative counters
            user.DelayHours = 0;
            user.OvertimeHours = 0;
            user.UnpaidLeaveDays = 0;
            user.Deductions = 0; // Reset advances

            _context.Users.Update(user);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Salary Approved and Saved Successfully" });
        }
    }
}
