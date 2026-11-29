using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Notifications;
using MVC.DAL.Enums;

namespace MVC.BLL.Services
{
    // تنفيذ قواعد التذكيرات للمواعيد والأدوية حسب الـ Logical Schema
    public class ReminderService : IReminderService
    {
        private readonly MediCareDbContext _dbContext;
        private readonly INotificationService _notificationService;

        public ReminderService(
            MediCareDbContext dbContext,
            INotificationService notificationService)
        {
            _dbContext = dbContext;
            _notificationService = notificationService;
        }

        public async Task ScheduleAppointmentReminderAsync(
            Guid appointmentId,
            string patientId,
            DateTimeOffset appointmentStartUtc,
            DateTimeOffset confirmedAtUtc,
            bool saveChanges = true,
            CancellationToken cancellationToken = default)
        {
            var timeUntilStart = appointmentStartUtc - confirmedAtUtc;
            bool sendImmediately = timeUntilStart < TimeSpan.FromHours(24);

            var reminder = new Reminder
            {
                AppointmentId = appointmentId,
                DueAtUtc = sendImmediately ? confirmedAtUtc : appointmentStartUtc.AddHours(-24),
                Status = sendImmediately ? ReminderStatus.Sent : ReminderStatus.Pending
            };

            _dbContext.Reminders.Add(reminder);

            // لو الحجز قبل الميعاد بأقل من 24 ساعة: نبعت التذكير فوراً بعد تأكيد الحجز
            if (sendImmediately)
            {
                await _notificationService.CreateAsync(new CreateNotificationDto
                {
                    UserId = patientId,
                    EventType = NotificationEventType.AppointmentReminder,
                    Title = "Appointment Reminder",
                    Body = "You have an upcoming appointment soon.",
                    AppointmentId = appointmentId
                }, saveChanges: false, cancellationToken: cancellationToken);
            }

            if (saveChanges)
                await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task CancelAppointmentReminderAsync(
            Guid appointmentId,
            bool saveChanges = true,
            CancellationToken cancellationToken = default)
        {
            var pending = await _dbContext.Reminders
                .Where(r => r.AppointmentId == appointmentId && r.Status == ReminderStatus.Pending)
                .ToListAsync(cancellationToken);

            if (pending.Count == 0)
                return;

            foreach (var r in pending)
                r.Status = ReminderStatus.Cancelled;

            if (saveChanges)
                await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task ReplaceAppointmentReminderOnRescheduleAsync(
            Guid appointmentId,
            string patientId,
            DateTimeOffset newAppointmentStartUtc,
            DateTimeOffset rescheduledAtUtc,
            bool saveChanges = true,
            CancellationToken cancellationToken = default)
        {
            // الاستثناء الوحيد في الـ Schema: Physical Delete لكل تذكيرات وإشعارات الميعاد القديم
            var oldReminders = await _dbContext.Reminders
                .Where(r => r.AppointmentId == appointmentId)
                .ToListAsync(cancellationToken);

            if (oldReminders.Count > 0)
                _dbContext.Reminders.RemoveRange(oldReminders);

            await _notificationService.DeleteAppointmentNotificationsAsync(
                appointmentId, saveChanges: false, cancellationToken: cancellationToken);

            await ScheduleAppointmentReminderAsync(
                appointmentId,
                patientId,
                newAppointmentStartUtc,
                rescheduledAtUtc,
                saveChanges: false,
                cancellationToken: cancellationToken);

            if (saveChanges)
                await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task ScheduleMedicationRemindersAsync(
            Guid prescriptionMedicineId,
            IReadOnlyList<DateTimeOffset> dueTimesUtc,
            bool saveChanges = true,
            CancellationToken cancellationToken = default)
        {
            if (dueTimesUtc.Count == 0)
                return;

            var existingDueTimes = await _dbContext.Reminders
                .AsNoTracking()
                .Where(r => r.PrescriptionMedicineId == prescriptionMedicineId && r.Status != ReminderStatus.Cancelled)
                .Select(r => r.DueAtUtc)
                .ToListAsync(cancellationToken);

            var existingSet = existingDueTimes.ToHashSet();

            foreach (var due in dueTimesUtc.Distinct())
            {
                if (existingSet.Contains(due))
                    continue;

                _dbContext.Reminders.Add(new Reminder
                {
                    PrescriptionMedicineId = prescriptionMedicineId,
                    DueAtUtc = due,
                    Status = ReminderStatus.Pending
                });
            }

            if (saveChanges)
                await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task CancelPendingMedicationRemindersAsync(
            Guid prescriptionMedicineId,
            bool saveChanges = true,
            CancellationToken cancellationToken = default)
        {
            var pending = await _dbContext.Reminders
                .Where(r => r.PrescriptionMedicineId == prescriptionMedicineId && r.Status == ReminderStatus.Pending)
                .ToListAsync(cancellationToken);

            if (pending.Count == 0)
                return;

            foreach (var r in pending)
                r.Status = ReminderStatus.Cancelled;

            if (saveChanges)
                await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}