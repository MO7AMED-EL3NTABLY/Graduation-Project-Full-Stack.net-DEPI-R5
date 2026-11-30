using MVC.DAL.Constants;
using MVC.DAL.Enums;

namespace MVC.BLL.Common
{
    // Which notification events each role receives (and sees in the notification settings page)
    public static class NotificationAudience
    {
        public static readonly NotificationEventType[] Patient =
        {
            NotificationEventType.AppointmentConfirmed,
            NotificationEventType.AppointmentCancelled,
            NotificationEventType.AppointmentReminder,
            NotificationEventType.MedicationReminder,
            NotificationEventType.PrescriptionExpiring,
            NotificationEventType.ScanOrderCreated,
            NotificationEventType.ChatMessageReceived,
            NotificationEventType.SupportMessageReceived
        };

        public static readonly NotificationEventType[] Doctor =
        {
            NotificationEventType.AppointmentConfirmed,
            NotificationEventType.AppointmentCancelled,
            NotificationEventType.ChatMessageReceived,
            NotificationEventType.SupportMessageReceived
        };

        public static readonly NotificationEventType[] Admin =
        {
            NotificationEventType.DoctorAwaitingApproval,
            NotificationEventType.DocumentReplacementSubmitted,
            NotificationEventType.ProfileChangeRequested,
            NotificationEventType.SupportMessageFromUser
        };

        public static NotificationEventType[] For(string role) => role switch
        {
            AppRoles.Admin => Admin,
            AppRoles.Doctor => Doctor,
            _ => Patient
        };
    }
}
