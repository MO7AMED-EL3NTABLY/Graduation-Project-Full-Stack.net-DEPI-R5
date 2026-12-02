using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.DAL.Enums;

namespace MVC.PL.ViewModels.Dashboard;

public class PatientMedicationTodayVm
{
    public string MedicineName { get; set; } = "";
    public string Dosage { get; set; } = "";
    public DateTime ScheduledCairo { get; set; }
    public DoseLogStatus Status { get; set; }
}

public class PatientActivePrescriptionVm
{
    public Guid PrescriptionId { get; set; }
    public string Diagnosis { get; set; } = "";
    public string DoctorName { get; set; } = "";
    public TreatmentType TreatmentType { get; set; }
    public int MedicineCount { get; set; }
}

public class PatientRecentNotificationVm
{
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedCairo { get; set; }
    public bool IsRead { get; set; }
}

public class PatientDashboardViewModel
{
    public string FirstName { get; set; } = "";
    public int UpcomingCount { get; set; }
    public int UnreadNotifications { get; set; }
    public int ActiveChats { get; set; }
    public MyAppointmentDto? NextAppointment { get; set; }
    public decimal NextAppointmentFee { get; set; }
    public IReadOnlyList<MyAppointmentDto> UpcomingAppointments { get; set; } = Array.Empty<MyAppointmentDto>();
    public IReadOnlyList<PatientMedicationTodayVm> TodayMedications { get; set; } = Array.Empty<PatientMedicationTodayVm>();
    public IReadOnlyList<PatientActivePrescriptionVm> ActivePrescriptions { get; set; } = Array.Empty<PatientActivePrescriptionVm>();
    public IReadOnlyList<PatientRecentNotificationVm> RecentNotifications { get; set; } = Array.Empty<PatientRecentNotificationVm>();
}

public class DoctorDayChartPointVm
{
    public DateOnly Date { get; set; }
    public int Booked { get; set; }
    public int Completed { get; set; }
    public int Missed { get; set; }
}

public class DoctorNextPatientVm
{
    public Guid AppointmentId { get; set; }
    public string PatientName { get; set; } = "";
    public int TurnNumber { get; set; }
    public AppointmentStatus Status { get; set; }
    public string LocationName { get; set; } = "";
}

public class DoctorDashboardViewModel
{
    public string DoctorName { get; set; } = "";
    public bool IsApproved { get; set; } = true;
    public string Period { get; set; } = "today"; // today | week | month
    public int BookedCount { get; set; }
    public int CompletedCount { get; set; }
    public int MissedCount { get; set; }
    public int WaitingCount { get; set; }
    public int CompletedPercent => BookedCount > 0 ? (int)Math.Round(CompletedCount * 100.0 / BookedCount) : 0;
    public DoctorQueueDto TodayQueue { get; set; } = new();
    public int UnreadNotifications { get; set; }
    public int ActiveChats { get; set; }
    public IReadOnlyList<DoctorDayChartPointVm> Last7Days { get; set; } = Array.Empty<DoctorDayChartPointVm>();
    public IReadOnlyList<DoctorNextPatientVm> NextInQueue { get; set; } = Array.Empty<DoctorNextPatientVm>();
}

public class AdminMonthRevenueVm
{
    public int Month { get; set; }
    public decimal Revenue { get; set; }
    public bool IsCurrent { get; set; }
}

public class AdminSpecialtyRevenueVm
{
    public string NameEn { get; set; } = "";
    public string NameAr { get; set; } = "";
    public decimal Revenue { get; set; }
    public int PercentOfTop { get; set; }
}

public class AdminDashboardViewModel
{
    public int Year { get; set; }
    public int BookingsToday { get; set; }
    public int BookingsMonth { get; set; }
    public int BookingsYear { get; set; }
    public decimal RevenueToday { get; set; }
    public decimal RevenueMonth { get; set; }
    public decimal RevenueYear { get; set; }

    public int MonthCompleted { get; set; }
    public int MonthConfirmed { get; set; }
    public int MonthMissed { get; set; }
    public int MonthCancelled { get; set; }
    public int MonthTotal => MonthCompleted + MonthConfirmed + MonthMissed + MonthCancelled;

    public int PendingDoctorApprovals { get; set; }
    public int PendingDocumentReplacements { get; set; }
    public int PendingChangeRequests { get; set; }
    public int SupportAwaitingReply { get; set; }

    public IReadOnlyList<AdminMonthRevenueVm> MonthlyRevenue { get; set; } = Array.Empty<AdminMonthRevenueVm>();
    public IReadOnlyList<AdminSpecialtyRevenueVm> RevenueBySpecialty { get; set; } = Array.Empty<AdminSpecialtyRevenueVm>();
    public AdminAppointmentsResultDto Appointments { get; set; } = new();
}
