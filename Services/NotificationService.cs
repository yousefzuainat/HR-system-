using Microsoft.EntityFrameworkCore;
using YousefZuaianatAPI.Data;
using YousefZuaianatAPI.Models;

namespace YousefZuaianatAPI.Services
{
    public class NotificationService : INotificationService
    {
        private readonly ApplicationDbContext _context;
        private readonly FirebaseService _firebaseService;

        public NotificationService(ApplicationDbContext context, FirebaseService firebaseService)
        {
            _context = context;
            _firebaseService = firebaseService;
        }

        public async Task CreateNotification(int userId, string title, string message, string type = "System", string? relatedEntityId = null)
        {
            // 1. Save to Database
            var notification = new Notification
            {
                UserId = userId,
                Title = title,
                Message = message,
                CreatedAt = DateTime.UtcNow,
                IsRead = false,
                Type = type,
                RelatedEntityId = relatedEntityId
            };

            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync();

            // 2. Send Push Notification (if user has device)
            var userDevice = await _context.UserDevices
                .Where(ud => ud.UserId == userId)
                .OrderByDescending(ud => ud.LastUpdated)
                .FirstOrDefaultAsync();

            if (userDevice != null && !string.IsNullOrEmpty(userDevice.FcmToken))
            {
                await _firebaseService.SendNotification(userDevice.FcmToken, title, message, relatedEntityId);
            }
        }

        public async Task<List<Notification>> GetUserNotifications(int userId)
        {
            return await _context.Notifications
                .Where(n => n.UserId == userId)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();
        }

        public async Task MarkAsRead(int notificationId)
        {
            var notification = await _context.Notifications.FindAsync(notificationId);
            if (notification != null)
            {
                notification.IsRead = true;
                await _context.SaveChangesAsync();
            }
        }

        public async Task RegisterUserDevice(int userId, string fcmToken)
        {
            var existingDevice = await _context.UserDevices
                .FirstOrDefaultAsync(ud => ud.UserId == userId); // Simplified: One device per user for now

            if (existingDevice != null)
            {
                existingDevice.FcmToken = fcmToken;
                existingDevice.LastUpdated = DateTime.UtcNow;
            }
            else
            {
                _context.UserDevices.Add(new UserDevice
                {
                    UserId = userId,
                    FcmToken = fcmToken,
                    LastUpdated = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync();
        }
    }
}
