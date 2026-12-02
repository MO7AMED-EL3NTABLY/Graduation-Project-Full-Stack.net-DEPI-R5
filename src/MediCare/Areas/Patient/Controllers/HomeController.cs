using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;
using MVC.PL.Security;
using MVC.PL.ViewModels.Dashboard;
using System.Security.Claims;

namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Roles = AppRoles.Patient)]
public class HomeController : Controller
{
    private readonly IMyAppointmentsService _appointments;
    private readonly INotificationService _notifications;
    private readonly IChatService _chats;
    private readonly MediCareDbContext _db;

    public HomeController(
        IMyAppointmentsService appointments,
        INotificationService notifications,
        IChatService chats,
        MediCareDbContext db)
    {
        _appointments = appointments;
        _notifications = notifications;
        _chats = chats;
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        var upcoming = await _appointments.GetMyAppointmentsAsync(userId, upcoming: true);
        var unread = await _notifications.GetUnreadCountAsync(userId);
        var threads = await _chats.GetUserThreadsAsync(userId);
        var next = upcoming.FirstOrDefault();

        decimal nextFee = 0;
        if (next is not null)
        {
            nextFee = await _db.Appointments
                .AsNoTracking()
                .Where(a => a.AppointmentId == next.AppointmentId)
                .Select(a => a.VisitFee)
                .FirstOrDefaultAsync();
        }

        var today = CairoTime.Today();
        var dayStartUtc = CairoTime.ToUtc(today, new TimeOnly(0, 0));
        var dayEndUtc = CairoTime.ToUtc(today.AddDays(1), new TimeOnly(0, 0));

        var medsRaw = await _db.MedicationDoseLogs
            .AsNoTracking()
            .Where(d => d.PrescriptionMedicine.Prescription.Appointment.PatientId == userId
                        && d.Status != DoseLogStatus.Cancelled
                        && d.ScheduledAtUtc >= dayStartUtc
                        && d.ScheduledAtUtc < dayEndUtc)
            .OrderBy(d => d.ScheduledAtUtc)
            .Take(4)
            .Select(d => new
            {
                d.PrescriptionMedicine.MedicineName,
                d.PrescriptionMedicine.Dose,
                d.ScheduledAtUtc,
                d.Status
            })
            .ToListAsync();

        var meds = medsRaw.Select(m => new PatientMedicationTodayVm
        {
            MedicineName = m.MedicineName,
            Dosage = m.Dose,
            ScheduledCairo = CairoTime.ToCairo(m.ScheduledAtUtc),
            Status = m.Status
        }).ToList();

        var activeRx = await _db.Prescriptions
            .AsNoTracking()
            .Where(p => p.Appointment.PatientId == userId && p.Status == PrescriptionStatus.Active)
            .OrderByDescending(p => p.Appointment.AppointmentDate)
            .Take(3)
            .Select(p => new PatientActivePrescriptionVm
            {
                PrescriptionId = p.PrescriptionId,
                Diagnosis = p.Diagnosis,
                DoctorName = p.Appointment.Doctor.User.FullName,
                TreatmentType = p.TreatmentType,
                MedicineCount = p.Medicines.Count
            })
            .ToListAsync();

        var recentNotifsRaw = await _db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId && n.InAppEnabled)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(4)
            .Select(n => new { n.Title, n.Body, n.CreatedAtUtc, n.IsRead })
            .ToListAsync();

        var recentNotifs = recentNotifsRaw.Select(n => new PatientRecentNotificationVm
        {
            Title = n.Title,
            Body = n.Body,
            CreatedCairo = CairoTime.ToCairo(n.CreatedAtUtc),
            IsRead = n.IsRead
        }).ToList();

        var fullName = User.FindFirstValue(AppClaimsPrincipalFactory.FullNameClaim) ?? User.Identity?.Name ?? "";
        var firstName = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? fullName;

        var vm = new PatientDashboardViewModel
        {
            FirstName = firstName,
            UpcomingCount = upcoming.Count,
            UnreadNotifications = unread,
            ActiveChats = threads.Count,
            NextAppointment = next,
            NextAppointmentFee = nextFee,
            UpcomingAppointments = upcoming.Take(4).ToList(),
            TodayMedications = meds,
            ActivePrescriptions = activeRx,
            RecentNotifications = recentNotifs
        };

        return View(vm);
    }
}
