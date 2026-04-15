using YousefZuaianatAPI.Models;

namespace YousefZuaianatAPI.Services
{
    public interface INotificationService
    {
        Task CreateNotification(int userId, string title, string message, string type = "System", string? relatedEntityId = null);
        Task<List<Notification>> GetUserNotifications(int userId);
        Task MarkAsRead(int notificationId);
        Task RegisterUserDevice(int userId, string fcmToken);
    }
}
