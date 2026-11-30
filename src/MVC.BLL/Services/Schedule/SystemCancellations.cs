using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Schedule
{
    // System cancellations caused by a schedule change: deactivating a Shift, AdditionalShift or DoctorLocation
    // (Design Doc §6 and §7.5; Schema: Shifts, AdditionalShifts, DoctorLocations):
    //  - Confirmed -> Cancelled with no canceller and no reason (the system cancelled it, not a user)
    //  - the appointment's pending reminders -> Cancelled (rows kept)
    //  - one AppointmentCancelled notification to the patient, on the channels in their preferences
    //  - final: reactivating the shift or place never restores them
    // Nothing is saved here: the caller saves once, so the schedule change and the cancellations are one transaction.
    internal static class SystemCancellations
    {
        public static async Task<int> CancelAsync(
            MediCareDbContext db,
            INotificationService notifications,
            IReminderService reminders,
            IReadOnlyCollection<Appointment> appointments,
            DateTimeOffset nowUtc)
        {
            foreach (var appointment in appointments.Where(a => a.Status == AppointmentStatus.Confirmed))
            {
                appointment.Status = AppointmentStatus.Cancelled;
                appointment.CancelledAtUtc = nowUtc;
                appointment.CancelledByUserId = null;
                appointment.CancellationReason = null;

                await reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);
                await notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.PatientId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = $"Your appointment on {appointment.AppointmentDate:yyyy-MM-dd} was cancelled because the doctor changed the schedule. You can book another time.",
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }

            return appointments.Count;
        }

        // Start of each weekly-shift appointment's occurrence in Cairo time:
        // the shift's start, or the start of a SpecialWorkingHours exception on that date
        public static async Task<Dictionary<DateOnly, TimeOnly>> ExceptionStartsAsync(MediCareDbContext db, Guid shiftId, DateOnly fromDate) =>
            await db.ShiftExceptions
                .Where(e => e.ShiftId == shiftId && e.ExceptionDate >= fromDate
                            && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours && e.StartTime != null)
                .ToDictionaryAsync(e => e.ExceptionDate, e => e.StartTime!.Value);

        public static DateTime CairoNow() => CairoTime.Now(DateTimeOffset.UtcNow);
    }
}
