using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.PL.BackgroundServices
{
    // عامل خلفي (Worker) بيشتغل كل دقيقة لمعالجة التذكيرات المستحقة بشكل Idempotent بدون تكرار
    public class ReminderWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ReminderWorker> _logger;

        public ReminderWorker(IServiceScopeFactory scopeFactory, ILogger<ReminderWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));

            while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await ProcessDueRemindersAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Error while processing due reminders.");
                }
            }
        }

        private async Task ProcessDueRemindersAsync(CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MediCareDbContext>();
            var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

            var nowUtc = DateTimeOffset.UtcNow;
            var cairoTz = GetCairoTimeZone();

            var dueIds = await db.Reminders
                .AsNoTracking()
                .Where(r => r.Status == ReminderStatus.Pending && r.DueAtUtc <= nowUtc)
                .OrderBy(r => r.DueAtUtc)
                .Select(r => r.ReminderId)
                .Take(50)
                .ToListAsync(ct);

            foreach (var reminderId in dueIds)
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);

                // حجز مشروط (Idempotent): لو اتعالج قبل كده متعملش حاجة
                var reminder = await db.Reminders
                    .Include(r => r.Appointment!).ThenInclude(a => a.Shift)
                    .Include(r => r.Appointment!).ThenInclude(a => a.AdditionalShift)
                    .Include(r => r.PrescriptionMedicine!).ThenInclude(m => m.Prescription).ThenInclude(p => p.Appointment)
                    .FirstOrDefaultAsync(r => r.ReminderId == reminderId && r.Status == ReminderStatus.Pending, ct);

                if (reminder is null)
                {
                    await tx.RollbackAsync(ct);
                    continue;
                }

                if (reminder.AppointmentId.HasValue && reminder.Appointment is not null)
                {
                    var appt = reminder.Appointment;
                    var startTime = appt.Shift?.StartTime ?? appt.AdditionalShift?.StartTime ?? TimeOnly.MinValue;
                    var startLocal = appt.AppointmentDate.ToDateTime(startTime);
                    var startUtc = new DateTimeOffset(startLocal, cairoTz.GetUtcOffset(startLocal)).ToUniversalTime();

                    // حسب الـ Schema: نبعت التذكير المتأخر بس لو الحجز لسه Confirmed ومبدأش
                    if (appt.Status != AppointmentStatus.Confirmed || nowUtc >= startUtc)
                    {
                        reminder.Status = ReminderStatus.Cancelled;
                    }
                    else
                    {
                        reminder.Status = ReminderStatus.Sent;
                        await notificationService.CreateAsync(new CreateNotificationDto
                        {
                            UserId = appt.PatientId,
                            EventType = NotificationEventType.AppointmentReminder,
                            Title = "Appointment Reminder",
                            Body = $"Reminder: You have an appointment on {appt.AppointmentDate:yyyy-MM-dd} at {startTime:HH:mm}.",
                            AppointmentId = appt.AppointmentId
                        }, saveChanges: false, cancellationToken: ct);
                    }
                }
                else if (reminder.PrescriptionMedicineId.HasValue && reminder.PrescriptionMedicine is not null)
                {
                    var med = reminder.PrescriptionMedicine;
                    if (med.Status != PrescriptionMedicineStatus.Active)
                    {
                        reminder.Status = ReminderStatus.Cancelled;
                    }
                    else
                    {
                        reminder.Status = ReminderStatus.Sent;
                        await notificationService.CreateAsync(new CreateNotificationDto
                        {
                            UserId = med.Prescription.Appointment.PatientId,
                            EventType = NotificationEventType.MedicationReminder,
                            Title = "Medication Reminder",
                            Body = $"Time to take {med.MedicineName} ({med.Dose}).",
                            PrescriptionId = med.PrescriptionId
                        }, saveChanges: false, cancellationToken: ct);
                    }
                }

                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
        }

        private static TimeZoneInfo GetCairoTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); }
            catch { return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); }
        }
    }
}