using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Schedule
{
    // One place for every system cancellation (Schema: Appointments, Reminders, Notifications):
    // vacation, Shift / AdditionalShift / DoctorLocation deactivation, a blocked day, account suspension.
    //  - Confirmed -> Cancelled; CancelledByUserId is null (the system cancelled it, not a user)
    //  - CancellationReason: the optional reason typed by the doctor / Admin who caused it (empty -> NULL)
    //  - the appointment's Pending reminders -> Cancelled (rows kept)
    //  - AppointmentCancelled to the patient and/or the doctor, following their preferences
    //  - final: reactivating / removing the vacation never restores it
    // Nothing is saved here: the caller saves once, so the change and its cancellations are one transaction.
    internal static class SystemCancellations
    {
        public const int MaxReasonLength = 500;

        // Optional reason: trimmed; empty -> null; longer than 500 characters -> cut
        public static string? CleanReason(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return null;

            var trimmed = reason.Trim();
            return trimmed.Length > MaxReasonLength ? trimmed[..MaxReasonLength] : trimmed;
        }

        // patientMessage / doctorMessage: null = that side isn't notified
        // (a doctor isn't notified of cancellations they caused themselves)
        public static async Task CancelAsync(
            INotificationService notifications,
            IReminderService reminders,
            Appointment appointment,
            string? reason,
            DateTimeOffset nowUtc,
            string? patientMessage,
            string? doctorMessage = null)
        {
            if (appointment.Status != AppointmentStatus.Confirmed)
                return;

            appointment.Status = AppointmentStatus.Cancelled;
            appointment.CancelledAtUtc = nowUtc;
            appointment.CancelledByUserId = null;
            var cleanReason = CleanReason(reason);
            appointment.CancellationReason = cleanReason;
            var reasonSuffix = cleanReason is null ? "" : $" Reason: {cleanReason}"; // same style as an Admin cancellation

            await reminders.CancelAppointmentReminderAsync(appointment.AppointmentId, saveChanges: false);

            if (patientMessage is not null)
            {
                await notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.PatientId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = patientMessage + reasonSuffix,
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }

            if (doctorMessage is not null)
            {
                await notifications.CreateAsync(new CreateNotificationDto
                {
                    UserId = appointment.DoctorId,
                    EventType = NotificationEventType.AppointmentCancelled,
                    Title = "Appointment cancelled",
                    Body = doctorMessage + reasonSuffix,
                    AppointmentId = appointment.AppointmentId
                }, saveChanges: false);
            }
        }
    }
}
