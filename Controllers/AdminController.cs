using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity; // <--- required for PasswordHasher
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.DTOs;
using YousefZuaianatAPI.Models;
using YousefZuaianatAPI.Models.Enum;
using YousefZuaianatAPI.Services;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "admin")]
    public class AdminController : BaseApiController
    {
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _emailService;
        private readonly IRequestService _requestService; // Inject Service


        public AdminController(ApplicationDbContext context, IEmailService emailService, IRequestService requestService)
        {
            _context = context;
            _emailService = emailService;
            _requestService = requestService;
        }

        // ==========================================
        // 1. Create Users
        // ==========================================
        [HttpPost("CreateUser")]
        public async Task<IActionResult> CreateUser([FromBody] CreateUserDto dto)
        {
            // 1. Admin cannot create another Admin
            if (dto.Role == Role.admin)
            {
                return BadRequest("Admins cannot create other Admins.");
            }

            if (await _context.Users.AnyAsync(u => u.Email == dto.Email))
            {
                return BadRequest("Email already exists.");
            }

            // Fetch Current Admin to get CompanyId
            var currentUserId = CurrentUserId;
            var currentAdmin = await _context.Users.FindAsync(currentUserId);
            int? companyId = currentAdmin?.CompanyId;

            var newUser = new User
            {
                Name = dto.Name,
                Email = dto.Email,
                Role = dto.Role,
                Salary = dto.Salary,
                CompanyId = companyId, // Assign CompanyId
                CreatedAt = DateTime.UtcNow
            };

            // Assign CompanyId: If Admin has one, use it; otherwise, assuming Admin IS the company, use Admin's ID.
            newUser.CompanyId = companyId ?? currentUserId;
            
            // Hash the password
            newUser.PasswordHash = new PasswordHasher<User>().HashPassword(newUser, dto.Password);

            // Logic for Department Manager
            if (dto.Role == Role.DepartmentManager)
            {
                if (string.IsNullOrWhiteSpace(dto.DepartmentName))
                {
                    return BadRequest("Department Name is required for Department Managers.");
                }

                var newDepartment = new Department
                {
                    Name = dto.DepartmentName,
                    Description = dto.DepartmentDescription
                };

                _context.Departments.Add(newDepartment);
                await _context.SaveChangesAsync(); // Save to get Dept ID

                newUser.DepartmentId = newDepartment.Id;

                // Save User first (to get User ID)
                _context.Users.Add(newUser);
                await _context.SaveChangesAsync();

                // 2. Set Department ManagerId to this new User
                newDepartment.ManagerId = newUser.Id;
                _context.Departments.Update(newDepartment);

                // 3. Set User's ManagerId to themselves (Self-Managed)
                newUser.ManagerId = newUser.Id;
                _context.Users.Update(newUser); // Update user again

                await _context.SaveChangesAsync();
            }
            // Logic for Employee or HR
            else if (dto.Role == Role.Employee || dto.Role == Role.HR)
            {
                if (!dto.DirectManagerId.HasValue || dto.DirectManagerId.Value == 0)
                {
                    return BadRequest("Direct Manager ID is required for Employees and HR.");
                }

                if (dto.Salary <= 0)
                {
                    return BadRequest("Salary is required and must be greater than 0 for Employees and HR.");
                }

                // Find the manager
                var manager = await _context.Users.FindAsync(dto.DirectManagerId.Value);
                if (manager == null)
                {
                    return BadRequest("The specified manager does not exist.");
                }

                // Check if manager has a department
                if (manager.DepartmentId == null)
                {
                    return BadRequest("The specified manager is not assigned to any department, so the employee cannot be assigned.");
                }

                // Assign User's Manager and Department match the Manager's
                newUser.ManagerId = manager.Id;
                newUser.DepartmentId = manager.DepartmentId;

                _context.Users.Add(newUser);
                await _context.SaveChangesAsync();
            }
            // Logic for other roles (like SuperAdmin) or fallback
            else
            {
                _context.Users.Add(newUser);
                await _context.SaveChangesAsync();
            }

            // =======================
            // Email Sending
            // =======================
            string emailBody = $@"
  <h2>Welcome {newUser.Name}</h2>
  <p>Your account has been created successfully.</p>

<p><b>Email:</b> {newUser.Email}</p>
<p><b>Password:</b> {dto.Password}</p>

<p>Please login and change your password immediately.</p>
";

            try
            {
                await _emailService.SendEmailAsync(
                    newUser.Email,
                    "Your Account Credentials",
                    emailBody
                );
            }
            catch (Exception ex)
            {
                // If email fails, return OK but with warning
                return Ok(new
                {
                    Message = "User created successfully, but email failed to send.",
                    UserId = newUser.Id,
                    EmailError = ex.Message
                });
            }


            return Ok(new { Message = "User created successfully", UserId = newUser.Id });
        }

        // ==========================================
        // 1.1 Get All Employees (Filtered by Company)
        // ==========================================
        [HttpGet("employees")]
        public async Task<IActionResult> GetAllEmployees()
        {
            var currentUserId = CurrentUserId;
            var currentAdmin = await _context.Users.FindAsync(currentUserId);
            
            // If Admin has no CompanyId, use their own ID as the company identifier
            int? companyId = currentAdmin?.CompanyId ?? currentUserId;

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
                    u.Salary, 
                    u.CompanyId 
                }) 
                .ToListAsync();
            return Ok(users);
        }

        // ==========================================
        // 2 & 6. Manage All Requests (View & Respond)
        // ==========================================
        [HttpGet("GetAllRequests")]
        public async Task<IActionResult> GetAllRequests()
        {
            var currentUserId = CurrentUserId;
            var currentAdmin = await _context.Users.FindAsync(currentUserId);
            int? companyId = currentAdmin?.CompanyId ?? currentUserId;

            var requests = await _context.Requests
                .Include(r => r.User)
                .Where(r => r.User.CompanyId == companyId)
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

        [HttpPost("RespondToRequest")]
        public async Task<IActionResult> RespondToRequest([FromBody] RequestResponseDto dto)
        {
            // Admin ID derived from context or fallback
            var adminId = CurrentUserId ?? 1;

            var result = await _requestService.ProcessRequestChange(
                dto.RequestId,
                dto.IsApproved,
                dto.RejectionReason,
                adminId,
                nameof(Role.admin));

            if (!result.Success)
            {
                if (result.Message == "Request not found.") return NotFound(result.Message);
                return BadRequest(result.Message);
            }

            return Ok(new { Message = result.Message });
        }

        // ==========================================
        // 3. Update User
        // ==========================================
        [HttpPut("UpdateUser/{id}")]
        public async Task<IActionResult> UpdateUser(int id, [FromBody] UpdateUserDto dto)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound("User not found.");

            if (user.Role == Role.admin)
            {
                return Forbid("Cannot modify another Admin account.");
            }

            bool credentialsChanged = false;
            string newPassword = "";

            if (!string.IsNullOrWhiteSpace(dto.Name)) user.Name = dto.Name;
            
            if (!string.IsNullOrWhiteSpace(dto.Email) && dto.Email != user.Email) 
            {
                user.Email = dto.Email;
                credentialsChanged = true;
            }

            if (!string.IsNullOrWhiteSpace(dto.Password))
            {
                user.PasswordHash = new PasswordHasher<User>().HashPassword(user, dto.Password);
                newPassword = dto.Password;
                credentialsChanged = true;
            }

            if (dto.DepartmentId.HasValue && dto.DepartmentId.Value != 0)
                user.DepartmentId = dto.DepartmentId;

            if (dto.ManagerId.HasValue && dto.ManagerId.Value != 0)
            {
                user.ManagerId = dto.ManagerId;
                var manager = await _context.Users.Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == dto.ManagerId);
                if (manager != null)
                {
                    user.DepartmentId = manager.DepartmentId;
                }
            }

            _context.Users.Update(user);
            await _context.SaveChangesAsync();

            // Send Email if credentials changed
            if (credentialsChanged)
            {
                string emailBody = $@"
      <h2>Account Update Notification</h2>
      <p>Your account details have been updated by the Administrator.</p>
      <p><b>Name:</b> {user.Name}</p>
      <p><b>Email:</b> {user.Email}</p>
      {(string.IsNullOrEmpty(newPassword) ? "<p><b>Password:</b> <i>Unchanged</i></p>" : $"<p><b>New Password:</b> {newPassword}</p>")}
      <p>Please login with these credentials.</p>";

                try
                {
                    await _emailService.SendEmailAsync(user.Email, "Account Details Updated", emailBody);
                }
                catch (Exception){}
            }

            return Ok(new { Message = "User updated successfully." });
        }

        // ==========================================
        // 4. Delete User
        // ==========================================
        [HttpDelete("DeleteUser/{id}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            var user = await _context.Users.Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == id);
            if (user == null) return NotFound("User not found.");

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Delete Related Data First (which might block User delete)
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
                
                var chatMessages = _context.ChatMessages.Where(m => m.SenderId == id);
                _context.ChatMessages.RemoveRange(chatMessages);

                var chatRequests = _context.ChatRequests.Where(cr => cr.RequesterId == id || cr.TargetDepartmentHeadId == id || cr.RequesterDepartmentHeadId == id);
                _context.ChatRequests.RemoveRange(chatRequests);

                // 2. Unlink Employees managed by this user (Important for circular deps)
                var employeesManaged = _context.Users.Where(u => u.ManagerId == id);
                foreach (var emp in employeesManaged)
                {
                    emp.ManagerId = null; 
                }

                // 3. Handle Department Logic (Circular Dependency: User -> Department -> User(Manager))
                var managedDept = await _context.Departments.FirstOrDefaultAsync(d => d.ManagerId == id);
                
                if (managedDept != null)
                {
                    // Unlink other employees from this department BEFORE deleting it
                    var deptEmps = _context.Users.Where(u => u.DepartmentId == managedDept.Id);
                    foreach(var de in deptEmps) 
                    { 
                        de.DepartmentId = null; // Break link to department
                        if(de.ManagerId == id) de.ManagerId = null; // Break link to manager being deleted
                    }
                    
                    // CRITICAL: Break the circular link for the User being deleted
                    user.DepartmentId = null;
                    if (user.ManagerId == id) user.ManagerId = null;

                    // Clear the ManagerId on the Department to allow User deletion if Department deletion is delayed
                    // But we want to delete Department too. 
                    // To safely delete distinct entities referencing each other:
                    //   a. Break links (set Nullable FKs to null)
                    //   b. SaveChanges (updates DB to state with no FKs)
                    //   c. Delete rows
                    
                    managedDept.ManagerId = null;
                    await _context.SaveChangesAsync(); // Apply unlinking

                    _context.Departments.Remove(managedDept);
                }
                else 
                {
                    // Even if no dept, clear self-ManagerId reference or Dept reference if any
                     user.DepartmentId = null;
                     if (user.ManagerId == id) user.ManagerId = null;
                     await _context.SaveChangesAsync();
                }

                // 4. Delete the User
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();
                return Ok(new { Message = "User and all related data deleted successfully." });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, $"Delete failed: {ex.Message}");
            }
        }

        // ==========================================
        // 7. Update Department
        // ==========================================
        [HttpPut("UpdateDepartment/{id}")]
        public async Task<IActionResult> UpdateDepartment(int id, [FromBody] UpdateDepartmentDto dto)
        {
            var department = await _context.Departments.FindAsync(id);
            if (department == null) return NotFound("Department not found.");

            department.Name = dto.Name;
            if (dto.Description != null) department.Description = dto.Description;

            if (dto.ManagerId.HasValue)
            {
                var manager = await _context.Users.FindAsync(dto.ManagerId.Value);
                if (manager != null)
                {
                    department.ManagerId = manager.Id;
                    // Ensure manager is linked to this department?
                    if (manager.DepartmentId != id)
                    {
                        manager.DepartmentId = id;
                        _context.Users.Update(manager);
                    }
                }
            }

            _context.Departments.Update(department);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Department updated successfully." });
        }
    }
}
