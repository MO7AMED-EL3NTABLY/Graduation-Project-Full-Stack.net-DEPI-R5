using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Enums;

namespace MVC.BLL.Services
{
    // Module 6: sends pending Email / SMS after the commit, max 3 attempts
    // (now -> after 1 minute -> after 5 more minutes). Moved from NotificationDeliveryWorker; same behavior.
    public class NotificationDeliveryService : INotificationDeliveryService
    {
        private const int MaxAttempts = 3;

        private readonly MediCareDbContext _db;
        private readonly IEmailSender _emailSender; // SMTP, or the log in Development (same as the accounts module)
        private readonly ISmsSender _smsSender;

        public NotificationDeliveryService(MediCareDbContext db, IEmailSender emailSender, ISmsSender smsSender)
        {
            _db = db;
            _emailSender = emailSender;
            _smsSender = smsSender;
        }

        public async Task<int> DeliverPendingAsync(CancellationToken ct = default)
        {
            var pendingList = await _db.Notifications
                .Include(n => n.User)
                .Where(n => n.EmailStatus == DeliveryStatus.Pending || n.SmsStatus == DeliveryStatus.Pending)
                .OrderBy(n => n.CreatedAtUtc)
                .Take(30)
                .ToListAsync(ct);

            var nowUtc = DateTimeOffset.UtcNow;

            foreach (var notification in pendingList)
            {
                if (notification.EmailStatus == DeliveryStatus.Pending && IsRetryDue(notification.CreatedAtUtc, notification.EmailRetryCount, nowUtc))
                {
                    await TrySendEmailAsync(notification, ct);
                }

                if (notification.SmsStatus == DeliveryStatus.Pending && IsRetryDue(notification.CreatedAtUtc, notification.SmsRetryCount, nowUtc))
                {
                    await TrySendSmsAsync(notification, ct);
                }
            }

            return pendingList.Count;
        }

        // المحاولة 1: فورية | المحاولة 2: بعد دقيقة | المحاولة 3: بعد 5 دقائق إضافية
        private static bool IsRetryDue(DateTimeOffset createdAtUtc, int retryCount, DateTimeOffset nowUtc)
        {
            return retryCount switch
            {
                0 => true,
                1 => nowUtc >= createdAtUtc.AddMinutes(1),
                2 => nowUtc >= createdAtUtc.AddMinutes(6),
                _ => false
            };
        }

        private async Task TrySendEmailAsync(Notification notification, CancellationToken ct)
        {
            // إعادة فحص قبل الإرسال الخارجي (تطبيقاً لقاعدة الـ Schema)
            var stillPending = await _db.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.NotificationId == notification.NotificationId && n.EmailStatus == DeliveryStatus.Pending, ct);

            if (!stillPending || string.IsNullOrWhiteSpace(notification.User.Email))
                return;

            try
            {
                var accepted = await _emailSender.SendAsync(notification.User.Email, notification.Title,
                    EmailTemplates.NotificationEmail(notification.Title, notification.Body));
                if (!accepted)
                    throw new InvalidOperationException("The mail server did not accept the notification email."); // Retried (max 3)
                notification.EmailStatus = DeliveryStatus.Sent;
                notification.EmailLastError = null; // تصفير آخر خطأ عند النجاح
            }
            catch (Exception ex)
            {
                notification.EmailRetryCount++;
                notification.EmailLastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                if (notification.EmailRetryCount >= MaxAttempts)
                    notification.EmailStatus = DeliveryStatus.Failed;
            }

            await _db.SaveChangesAsync(ct);
        }

        private async Task TrySendSmsAsync(Notification notification, CancellationToken ct)
        {
            var stillPending = await _db.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.NotificationId == notification.NotificationId && n.SmsStatus == DeliveryStatus.Pending, ct);

            if (!stillPending || string.IsNullOrWhiteSpace(notification.User.PhoneNumber))
                return;

            try
            {
                await _smsSender.SendAsync(notification.User.PhoneNumber, $"{notification.Title}: {notification.Body}");
                notification.SmsStatus = DeliveryStatus.Sent;
                notification.SmsLastError = null;
            }
            catch (Exception ex)
            {
                notification.SmsRetryCount++;
                notification.SmsLastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                if (notification.SmsRetryCount >= MaxAttempts)
                    notification.SmsStatus = DeliveryStatus.Failed;
            }

            await _db.SaveChangesAsync(ct);
        }
    }
}
