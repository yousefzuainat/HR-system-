using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YousefZuaianatAPI.DTOs; // If I need DTOs, I might create one inline or use a simple object
using YousefZuaianatAPI.Services;

namespace YousefZuaianatAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class NotificationController : BaseApiController
    {
        private readonly INotificationService _notificationService;

        public NotificationController(INotificationService notificationService)
        {
            _notificationService = notificationService;
        }

        [HttpGet]
        public async Task<IActionResult> GetNotifications()
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized();

            var notifications = await _notificationService.GetUserNotifications(userId.Value);
            return Ok(notifications);
        }

        [HttpPost("{id}/read")]
        public async Task<IActionResult> MarkAsRead(int id)
        {
            await _notificationService.MarkAsRead(id);
            return Ok(new { Message = "Marked as read" });
        }

        [HttpPost("fcm-token")]
        public async Task<IActionResult> RegisterFcmToken([FromBody] FcmTokenDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized();

            await _notificationService.RegisterUserDevice(userId.Value, dto.Token);
            return Ok(new { Message = "Token registered" });
        }
    }

    public class FcmTokenDto
    {
        public required string Token { get; set; }
    }
}
