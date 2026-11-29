using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Prescriptions
{
    // Patient - Medications page (Figma P08): one day's doses + the week strip
    public class MedicationDayDto
    {
        public DateOnly Date { get; set; } // Cairo date shown
        public DateOnly Today { get; set; } // Cairo today
        public List<DateOnly> WeekDays { get; set; } = new(); // Sunday..Saturday around Date
        public List<DateOnly> DaysWithDoses { get; set; } = new(); // Dots on the week strip
        public List<DoseDto> Doses { get; set; } = new(); // Pending + Taken (Cancelled is history and isn't listed)
        public List<UpcomingReminderDto> UpcomingToday { get; set; } = new();
        public bool EmailReminders { get; set; }
        public bool SmsReminders { get; set; }
        public bool InAppReminders { get; set; }
    }

    public class DoseDto
    {
        public Guid MedicationDoseLogId { get; set; }
        public string MedicineName { get; set; } = string.Empty;
        public string Dose { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty; // Which prescription
        public TimeOnly Time { get; set; } // Cairo time
        public DoseLogStatus Status { get; set; }
        public bool CanMarkTaken { get; set; } // Pending and not on a future day
    }

    public class UpcomingReminderDto
    {
        public string MedicineName { get; set; } = string.Empty;
        public string Dose { get; set; } = string.Empty;
        public TimeOnly Time { get; set; }
    }
}
