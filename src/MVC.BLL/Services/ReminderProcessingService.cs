using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services
{
    // Module 6: processes the due reminders, idempotently (moved from ReminderWorker; same behavior).
    // Each reminder is claimed only while it is still Pending, in its own transaction, so a restart
    // or a second run never sends it twice.
    public class ReminderProcessingService : IReminderProcessingService
    {
        private readonly MediCareDbContext _db;
        private readonly INotificationService _notifications;

        public ReminderProcessingService(MediCareDbContext db, INotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
        }

        public async Task<int> ProcessDueRemindersAsync(CancellationToken ct = default)
        {
            var nowUtc = DateTimeOffset.UtcNow;

            var dueIds = await _db.Reminders
                .AsNoTracking()
                .Where(r => r.Status == ReminderStatus.Pending && r.DueAtUtc <= nowUtc)
                .OrderBy(r => r.DueAtUtc)
                .Select(r => r.ReminderId)
                .Take(50)
                .ToListAsync(ct);

            var handled = 0;
            foreach (var reminderId in dueIds)
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);

                // حجز مشروط (Idempotent): لو اتعالج قبل كده متعملش حاجة
                var reminder = await _db.Reminders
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

                    // special working hours replace the weekly shift's start on that date
                    if (appt.ShiftId is Guid shiftId)
                    {
                        var specialStart = await _db.ShiftExceptions
                            .AsNoTracking()
                            .Where(e => e.ShiftId == shiftId && e.ExceptionDate == appt.AppointmentDate
                                        && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours)
                            .Select(e => e.StartTime)
                            .FirstOrDefaultAsync(ct);
                        if (specialStart is TimeOnly special)
                            startTime = special;
                    }

                    var startUtc = CairoTime.ToUtc(appt.AppointmentDate, startTime);

                    // حسب الـ Schema: نبعت التذكير المتأخر بس لو الحجز لسه Confirmed ومبدأش
                    if (appt.Status != AppointmentStatus.Confirmed || nowUtc >= startUtc)
                    {
                        reminder.Status = ReminderStatus.Cancelled;
                    }
                    else
                    {
                        reminder.Status = ReminderStatus.Sent;
                        await _notifications.CreateAsync(new CreateNotificationDto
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
                        await _notifications.CreateAsync(new CreateNotificationDto
                        {
                            UserId = med.Prescription.Appointment.PatientId,
                            EventType = NotificationEventType.MedicationReminder,
                            Title = "Medication Reminder",
                            Body = $"Time to take {med.MedicineName} ({med.Dose}).",
                            PrescriptionId = med.PrescriptionId
                        }, saveChanges: false, cancellationToken: ct);
                    }
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                handled++;
            }

            return handled;
        }
    }
}
