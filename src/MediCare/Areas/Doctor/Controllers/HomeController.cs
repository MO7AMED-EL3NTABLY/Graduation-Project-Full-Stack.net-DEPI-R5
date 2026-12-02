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

namespace MVC.PL.Areas.Doctor.Controllers;

[Area("Doctor")]
[Authorize(Roles = AppRoles.Doctor)]
public class HomeController : Controller
{
    private readonly IDoctorQueueService _queue;
    private readonly INotificationService _notifications;
    private readonly IChatService _chats;
    private readonly MediCareDbContext _db;

    public HomeController(
        IDoctorQueueService queue,
        INotificationService notifications,
        IChatService chats,
        MediCareDbContext db)
    {
        _queue = queue;
        _notifications = notifications;
        _chats = chats;
        _db = db;
    }

    public async Task<IActionResult> Index(string period = "today")
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        period = period?.ToLowerInvariant() switch
        {
            "week" => "week",
            "month" => "month",
            _ => "today"
        };

        var today = CairoTime.Today();
        var fromDate = period switch
        {
            "week" => today.AddDays(-6),
            "month" => new DateOnly(today.Year, today.Month, 1),
            _ => today
        };

        var periodAppts = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == userId
                        && a.AppointmentDate >= fromDate
                        && a.AppointmentDate <= today
                        && a.Status != AppointmentStatus.Cancelled)
            .Select(a => new { a.AppointmentDate, a.Status })
            .ToListAsync();

        var last7Start = today.AddDays(-6);
        var last7Raw = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == userId
                        && a.AppointmentDate >= last7Start
                        && a.AppointmentDate <= today
                        && a.Status != AppointmentStatus.Cancelled)
            .Select(a => new { a.AppointmentDate, a.Status })
            .ToListAsync();

        var last7 = Enumerable.Range(0, 7)
            .Select(offset => last7Start.AddDays(offset))
            .Select(d =>
            {
                var dayItems = last7Raw.Where(x => x.AppointmentDate == d).ToList();
                return new DoctorDayChartPointVm
                {
                    Date = d,
                    Booked = dayItems.Count,
                    Completed = dayItems.Count(x => x.Status == AppointmentStatus.Completed),
                    Missed = dayItems.Count(x => x.Status == AppointmentStatus.Missed)
                };
            })
            .ToList();

        var todayQueue = await _queue.GetTodayQueueAsync(userId);
        var nextPatients = todayQueue.Shifts
            .SelectMany(s => s.Patients
                .Where(p => p.Status == AppointmentStatus.Confirmed)
                .Select(p => new DoctorNextPatientVm
                {
                    AppointmentId = p.AppointmentId,
                    PatientName = p.PatientName,
                    TurnNumber = p.TurnNumber,
                    Status = p.Status,
                    LocationName = s.LocationName
                }))
            .OrderBy(p => p.TurnNumber)
            .Take(4)
            .ToList();

        var fullName = User.FindFirstValue(AppClaimsPrincipalFactory.FullNameClaim) ?? User.Identity?.Name ?? "";
        var approvalStatus = await _db.DoctorProfiles
            .AsNoTracking()
            .Where(d => d.DoctorId == userId)
            .Select(d => d.ApprovalStatus)
            .FirstOrDefaultAsync();

        var vm = new DoctorDashboardViewModel
        {
            DoctorName = fullName,
            IsApproved = approvalStatus == ApprovalStatus.Approved,
            Period = period,
            BookedCount = periodAppts.Count,
            CompletedCount = periodAppts.Count(a => a.Status == AppointmentStatus.Completed),
            MissedCount = periodAppts.Count(a => a.Status == AppointmentStatus.Missed),
            WaitingCount = periodAppts.Count(a => a.Status == AppointmentStatus.Confirmed),
            TodayQueue = todayQueue,
            UnreadNotifications = await _notifications.GetUnreadCountAsync(userId),
            ActiveChats = (await _chats.GetUserThreadsAsync(userId)).Count,
            Last7Days = last7,
            NextInQueue = nextPatients
        };

        return View(vm);
    }
}
