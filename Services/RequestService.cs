using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.Models;
using YousefZuaianatAPI.Models.Enum;

namespace YousefZuaianatAPI.Services
{
    public class RequestService : IRequestService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public RequestService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        public async Task<RequestResult> ProcessRequestChange(int requestId, bool isApproved, string? rejectionReason, int approverId, string approverRole)
        {
            var request = await _context.Requests
                 .Include(r => r.User)
                 .FirstOrDefaultAsync(r => r.Id == requestId);

            if (request == null)
            {
                return new RequestResult { Success = false, Message = "Request not found." };
            }

            if (request.Status != RequestStatus.Pending)
            {
                return new RequestResult { Success = false, Message = "Request is already processed." };
            }

            if (!isApproved)
            {
                request.Status = RequestStatus.Rejected;
                request.RejectionReason = rejectionReason;
                
                // Notify User of Rejection
                await _notificationService.CreateNotification(
                    request.UserId, 
                    "تم رفض الطلب", 
                    $"تم رفض طلبك ({request.RequestType}) من قبل {approverRole}.", 
                    "Request", 
                    request.Id.ToString());
            }
            else
            {
                // Logic for Approval
                // 1. Annual/Sick Leave - Check Balance
                if (request.RequestType == RequestType.AnnualLeave || request.RequestType == RequestType.SickLeave)
                {
                    var result = await HandleLeaveBalance(request);
                    if (!result.Success) return result;
                }
                // 2. Unpaid Leave - Check Limit & Accumulate
                else if (request.RequestType == RequestType.UnpaidLeave)
                {
                    var result = await HandleUnpaidLimit(request);
                    if (!result.Success) return result;
                    
                    // -- NEW: Accumulate Unpaid Days for Salary
                    var user = await _context.Users.FindAsync(request.UserId);
                    if (user != null)
                    {
                        user.UnpaidLeaveDays += (int)(request.Amount ?? 1);
                        _context.Users.Update(user);
                    }
                }
                // 3. Advance - Check Salary/Deductions (Already updates Deductions in HandleAdvance)
                else if (request.RequestType == RequestType.Advance)
                {
                    var result = await HandleAdvance(request);
                    if (!result.Success) return result;
                }
                // 4. Overtime - Accumulate
                else if (request.RequestType == RequestType.Overtime)
                {
                    // -- NEW: Accumulate Overtime Hours for Salary
                    var user = await _context.Users.FindAsync(request.UserId);
                    if (user != null)
                    {
                        user.OvertimeHours += (double)(request.Amount ?? 0);
                        _context.Users.Update(user);
                    }
                }

                request.Status = RequestStatus.Approved;

                // Notify User of Approval
                await _notificationService.CreateNotification(
                    request.UserId, 
                    "تمت الموافقة على الطلب", 
                    $"تمت الموافقة على طلبك ({request.RequestType}).", 
                    "Request", 
                    request.Id.ToString());
            }

            // Record who approved/rejected
            request.ApprovedById = approverId;
            // request.ApprovedByRole = role; // Need to map string role to Enum if needed.
            // Simplified: We utilize the Role Enum if possible or just ignore for now as it's audit trail.
            // Let's parse role string to Enum if model has Enum.
            if (Enum.TryParse<Role>(approverRole, true, out var roleEnum))
            {
                request.ApprovedByRole = roleEnum;
            }

            await _context.SaveChangesAsync();
            return new RequestResult { Success = true, Message = $"Request {(isApproved ? "Approved" : "Rejected")}" };
        }

        private async Task<RequestResult> HandleUnpaidLimit(Request request)
        {
            int maxUnpaid = 10; // CONSTANT
            int daysRequested = (int)(request.Amount ?? 1);

            var usedUnpaid = await _context.Requests
                .Where(r => r.UserId == request.UserId && r.RequestType == RequestType.UnpaidLeave && r.Status == RequestStatus.Approved)
                .SumAsync(r => r.Amount ?? 1);

            if ((usedUnpaid + daysRequested) > maxUnpaid)
            {
                return new RequestResult { Success = false, Message = $"Insufficient Unpaid Leave balance. Limit is {maxUnpaid} days. Used: {usedUnpaid}." };
            }
            return new RequestResult { Success = true };
        }

        private async Task<RequestResult> HandleLeaveBalance(Request request)
        {
            int daysRequested = (int)(request.Amount ?? 1);
            string leaveTypeStr = (request.RequestType == RequestType.SickLeave) ? "Sick" : "Annual";
            int maxDays = 14; // CONSTANT

            var leaveBalance = await _context.LeaveBalances
                .FirstOrDefaultAsync(lb => lb.UserId == request.UserId && lb.LeaveType == leaveTypeStr);

            if (leaveBalance != null)
            {
                if (leaveBalance.Remaining >= daysRequested)
                {
                    leaveBalance.Remaining -= daysRequested;
                    _context.LeaveBalances.Update(leaveBalance);
                    return new RequestResult { Success = true };
                }
                else
                {
                    return new RequestResult { Success = false, Message = $"Insufficient {leaveTypeStr} leave balance. Remaining: {leaveBalance.Remaining}" };
                }
            }
            else
            {
                // First time
                leaveBalance = new LeaveBalance
                {
                    UserId = request.UserId,
                    LeaveType = leaveTypeStr,
                    Total = maxDays,
                    Remaining = maxDays - daysRequested
                };

                if (leaveBalance.Remaining < 0)
                {
                    return new RequestResult { Success = false, Message = $"Insufficient {leaveTypeStr} leave balance. Limit is {maxDays} days." };
                }

                _context.LeaveBalances.Add(leaveBalance);
                return new RequestResult { Success = true };
            }
        }

        private async Task<RequestResult> HandleAdvance(Request request)
        {
            var user = await _context.Users.FindAsync(request.UserId);
            if (user == null) return new RequestResult { Success = false, Message = "User not found" };

            var amount = request.Amount ?? 0;
            if ((user.Salary - user.Deductions) >= amount)
            {
                user.Deductions += amount;
                _context.Users.Update(user);
                return new RequestResult { Success = true };
            }
            else
            {
                return new RequestResult { Success = false, Message = $"Insufficient remaining salary. Salary: {user.Salary}, Deductions: {user.Deductions}" };
            }
        }
    }
}
