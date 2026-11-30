namespace MVC.DAL.Enums
{
    // Event type that creates a notification - Notifications.EventType and NotificationPreferences.EventType
    public enum NotificationEventType
    {
        AppointmentConfirmed, // Booking confirmed
        AppointmentCancelled, // Booking cancelled
        AppointmentReminder, // Appointment reminder
        MedicationReminder, // Medicine time reminder
        PrescriptionExpiring, // The prescription is about to be hidden
        ScanOrderCreated, // The doctor ordered a lab test or scan
        ChatMessageReceived, // New chat message
        SupportMessageReceived, // New reply from support

        // Admin events (Decision 2026-11-29: admins receive notifications too)
        DoctorAwaitingApproval, // A doctor finished email/phone verification (or resubmitted documents) and waits for review
        DocumentReplacementSubmitted, // An approved doctor uploaded a replacement license/certificate
        ProfileChangeRequested, // A doctor asked to change a protected field
        SupportMessageFromUser // A patient or doctor wrote to support
    }
}
