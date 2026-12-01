using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.PL.ViewModels.Dashboard;

public class PatientDashboardViewModel
{
    public int UpcomingCount { get; set; }
    public int UnreadNotifications { get; set; }
    public int ActiveChats { get; set; }
    public MyAppointmentDto? NextAppointment { get; set; }
    public IReadOnlyList<MyAppointmentDto> UpcomingAppointments { get; set; } = Array.Empty<MyAppointmentDto>();
}

public class DoctorDashboardViewModel
{
    public DoctorQueueDto TodayQueue { get; set; } = new();
    public int UnreadNotifications { get; set; }
    public int ActiveChats { get; set; }
}

public class AdminDashboardViewModel
{
    public int PendingDoctorApprovals { get; set; }
    public int PendingDocumentReplacements { get; set; }
    public int PendingChangeRequests { get; set; }
    public int SupportAwaitingReply { get; set; }
    public AdminAppointmentsResultDto Appointments { get; set; } = new();
}