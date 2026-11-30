using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Services;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Enums;

namespace MVC.Tests.Services
{
    // NotificationService.CreateAsync follows the user's preferences (Schema: Notifications and preferences).
    // EF Core InMemory: business logic only - SQL Server constraints are not checked here.
    public class NotificationServiceTests
    {
        private const string UserId = "patient-1";

        private static MediCareDbContext NewDb() =>
            new(new DbContextOptionsBuilder<MediCareDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()) // A fresh database for every test
                .Options);

        private static CreateNotificationDto Dto(Guid? prescriptionId = null, Guid? scanOrderId = null) => new()
        {
            UserId = UserId,
            EventType = NotificationEventType.ScanOrderCreated,
            Title = "New lab or scan request",
            Body = "Body",
            PrescriptionId = prescriptionId,
            ScanOrderId = scanOrderId
        };

        private static void Prefer(MediCareDbContext db, NotificationChannel channel, bool on) =>
            db.NotificationPreferences.Add(new NotificationPreference
            {
                UserId = UserId,
                EventType = NotificationEventType.ScanOrderCreated,
                Channel = channel,
                IsEnabled = on
            });

        [Fact]
        public async Task Defaults_are_email_and_inapp_on_sms_off()
        {
            using var db = NewDb();
            var id = await new NotificationService(db).CreateAsync(Dto());

            var n = await db.Notifications.SingleAsync(x => x.NotificationId == id);
            Assert.True(n.InAppEnabled);
            Assert.Equal(DeliveryStatus.Pending, n.EmailStatus);
            Assert.Equal(DeliveryStatus.NotRequired, n.SmsStatus);
            Assert.False(n.IsRead);
        }

        [Fact]
        public async Task No_row_when_all_three_channels_are_off()
        {
            using var db = NewDb();
            Prefer(db, NotificationChannel.Email, false);
            Prefer(db, NotificationChannel.InApp, false);
            Prefer(db, NotificationChannel.SMS, false);
            await db.SaveChangesAsync();

            var id = await new NotificationService(db).CreateAsync(Dto());

            Assert.Null(id);
            Assert.Empty(db.Notifications);
        }

        [Fact]
        public async Task InApp_off_still_creates_a_row_for_email_tracking()
        {
            using var db = NewDb();
            Prefer(db, NotificationChannel.InApp, false);
            await db.SaveChangesAsync();

            var id = await new NotificationService(db).CreateAsync(Dto());

            var n = await db.Notifications.SingleAsync(x => x.NotificationId == id);
            Assert.False(n.InAppEnabled); // Not shown in the inbox
            Assert.Equal(DeliveryStatus.Pending, n.EmailStatus);
        }

        [Fact]
        public async Task Sms_on_makes_sms_pending()
        {
            using var db = NewDb();
            Prefer(db, NotificationChannel.SMS, true);
            await db.SaveChangesAsync();

            var id = await new NotificationService(db).CreateAsync(Dto());

            Assert.Equal(DeliveryStatus.Pending, (await db.Notifications.SingleAsync(x => x.NotificationId == id)).SmsStatus);
        }

        [Fact]
        public async Task More_than_one_source_is_refused()
        {
            using var db = NewDb();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new NotificationService(db).CreateAsync(Dto(prescriptionId: Guid.NewGuid(), scanOrderId: Guid.NewGuid())));
        }

        [Fact]
        public async Task SaveChanges_false_leaves_the_save_to_the_caller()
        {
            using var db = NewDb();
            await new NotificationService(db).CreateAsync(Dto(), saveChanges: false);

            Assert.Empty(await db.Notifications.ToListAsync()); // Not saved yet: it belongs to the caller's transaction
            await db.SaveChangesAsync();
            Assert.Single(await db.Notifications.ToListAsync());
        }
    }
}
