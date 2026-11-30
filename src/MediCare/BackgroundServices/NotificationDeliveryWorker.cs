using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Enums;

namespace MVC.PL.BackgroundServices
{
    // عامل خلفي لإرسال Email و SMS بعد الـ Commit بحد أقصى 3 محاولات (فوري -> بعد دقيقة -> بعد 5 دقائق)
    public class NotificationDeliveryWorker : BackgroundService
    {
        private const int MaxAttempts = 3;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<NotificationDeliveryWorker> _logger;

        public NotificationDeliveryWorker(IServiceScopeFactory scopeFactory, ILogger<NotificationDeliveryWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));

            while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await ProcessPendingDeliveriesAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Error while delivering pending email/SMS notifications.");
                }
            }
        }

        private async Task ProcessPendingDeliveriesAsync(CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MediCareDbContext>();
            // The same senders as the accounts module: SMTP (or the log in Development) and the SMS sender
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            var smsSender = scope.ServiceProvider.GetRequiredService<ISmsSender>();

            var pendingList = await db.Notifications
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
                    await TrySendEmailAsync(db, emailSender, notification, ct);
                }

                if (notification.SmsStatus == DeliveryStatus.Pending && IsRetryDue(notification.CreatedAtUtc, notification.SmsRetryCount, nowUtc))
                {
                    await TrySendSmsAsync(db, smsSender, notification, ct);
                }
            }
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

        private async Task TrySendEmailAsync(
            MediCareDbContext db,
            IEmailSender emailSender,
            Notification notification,
            CancellationToken ct)
        {
            // إعادة فحص قبل الإرسال الخارجي (تطبيقاً لقاعدة الـ Schema)
            var stillPending = await db.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.NotificationId == notification.NotificationId && n.EmailStatus == DeliveryStatus.Pending, ct);

            if (!stillPending || string.IsNullOrWhiteSpace(notification.User.Email))
                return;

            try
            {
                var accepted = await emailSender.SendAsync(notification.User.Email, notification.Title,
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

            await db.SaveChangesAsync(ct);
        }

        private async Task TrySendSmsAsync(
            MediCareDbContext db,
            ISmsSender smsSender,
            Notification notification,
            CancellationToken ct)
        {
            var stillPending = await db.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.NotificationId == notification.NotificationId && n.SmsStatus == DeliveryStatus.Pending, ct);

            if (!stillPending || string.IsNullOrWhiteSpace(notification.User.PhoneNumber))
                return;

            try
            {
                await smsSender.SendAsync(notification.User.PhoneNumber, $"{notification.Title}: {notification.Body}");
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

            await db.SaveChangesAsync(ct);
        }
    }
}