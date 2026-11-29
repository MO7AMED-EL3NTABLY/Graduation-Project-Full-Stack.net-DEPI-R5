using Microsoft.EntityFrameworkCore;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Prescriptions
{
    // Builds a Notification row for Module 4 events (ScanOrderCreated, PrescriptionExpiring).
    // Channels come from the user's preferences at creation time (defaults when no row exists:
    // Email and InApp on, SMS off). The Module 6 worker sends Email/SMS after the transaction commits.
    // TODO(member 5): replace with the Module 6 notification service when it exists
    internal static class NotificationRows
    {
        public static async Task<Notification> NewAsync(MediCareDbContext db, string userId, NotificationEventType eventType,
                                                        string title, string body, DateTimeOffset nowUtc)
        {
            var prefs = await db.NotificationPreferences
                .Where(p => p.UserId == userId && p.EventType == eventType)
                .ToDictionaryAsync(p => p.Channel, p => p.IsEnabled);
            bool On(NotificationChannel channel, bool byDefault) => prefs.TryGetValue(channel, out var on) ? on : byDefault;

            return new Notification
            {
                NotificationId = Guid.NewGuid(),
                UserId = userId,
                EventType = eventType,
                Title = title,
                Body = body,
                IsRead = false,
                InAppEnabled = On(NotificationChannel.InApp, true),
                CreatedAtUtc = nowUtc,
                EmailStatus = On(NotificationChannel.Email, true) ? DeliveryStatus.Pending : DeliveryStatus.NotRequired,
                SmsStatus = On(NotificationChannel.SMS, false) ? DeliveryStatus.Pending : DeliveryStatus.NotRequired
            };
        }
    }
}
