using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;
using MVC.PL.ViewModels.Dashboard;

namespace MVC.PL.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.Admin)]
public class HomeController : Controller
{
    private readonly IDoctorApprovalService _approvals;
    private readonly IProfileChangeRequestService _changeRequests;
    private readonly ISupportService _support;
    private readonly IAdminAppointmentService _appointments;
    private readonly MediCareDbContext _db;

    public HomeController(
        IDoctorApprovalService approvals,
        IProfileChangeRequestService changeRequests,
        ISupportService support,
        IAdminAppointmentService appointments,
        MediCareDbContext db)
    {
        _approvals = approvals;
        _changeRequests = changeRequests;
        _support = support;
        _appointments = appointments;
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var today = CairoTime.Today();
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var yearStart = new DateOnly(today.Year, 1, 1);

        var yearAppts = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentDate >= yearStart && a.AppointmentDate <= today)
            .Select(a => new
            {
                a.AppointmentDate,
                a.Status,
                a.VisitFee,
                SpecEn = a.Doctor.Specialty.NameEn,
                SpecAr = a.Doctor.Specialty.NameAr
            })
            .ToListAsync();

        var activeYear = yearAppts.Where(a => a.Status != AppointmentStatus.Cancelled).ToList();
        var monthAll = yearAppts.Where(a => a.AppointmentDate >= monthStart).ToList();

        var monthlyRev = Enumerable.Range(1, 12)
            .Select(m => new AdminMonthRevenueVm
            {
                Month = m,
                Revenue = yearAppts
                    .Where(a => a.AppointmentDate.Month == m && a.Status == AppointmentStatus.Completed)
                    .Sum(a => a.VisitFee),
                IsCurrent = m == today.Month
            })
            .ToList();

        var specRevRaw = monthAll
            .Where(a => a.Status == AppointmentStatus.Completed)
            .GroupBy(a => new { a.SpecEn, a.SpecAr })
            .Select(g => new { g.Key.SpecEn, g.Key.SpecAr, Rev = g.Sum(x => x.VisitFee) })
            .OrderByDescending(x => x.Rev)
            .Take(4)
            .ToList();

        var topSpecRev = specRevRaw.FirstOrDefault()?.Rev ?? 1m;
        if (topSpecRev <= 0) topSpecRev = 1m;

        var specRev = specRevRaw.Select(x => new AdminSpecialtyRevenueVm
        {
            NameEn = x.SpecEn,
            NameAr = x.SpecAr,
            Revenue = x.Rev,
            PercentOfTop = (int)Math.Round((double)(x.Rev / topSpecRev * 100m))
        }).ToList();

        var approvals = await _approvals.GetCountsAsync();
        var changes = await _changeRequests.GetCountsAsync();
        var support = await _support.CountAwaitingReplyAsync();
        var recentAppts = await _appointments.SearchAsync(new AdminAppointmentFilterDto { Page = 1, PageSize = 5 });

        var vm = new AdminDashboardViewModel
        {
            Year = today.Year,
            BookingsToday = activeYear.Count(a => a.AppointmentDate == today),
            BookingsMonth = activeYear.Count(a => a.AppointmentDate >= monthStart),
            BookingsYear = activeYear.Count,
            RevenueToday = yearAppts.Where(a => a.AppointmentDate == today && a.Status == AppointmentStatus.Completed).Sum(a => a.VisitFee),
            RevenueMonth = monthAll.Where(a => a.Status == AppointmentStatus.Completed).Sum(a => a.VisitFee),
            RevenueYear = yearAppts.Where(a => a.Status == AppointmentStatus.Completed).Sum(a => a.VisitFee),
            MonthCompleted = monthAll.Count(a => a.Status == AppointmentStatus.Completed),
            MonthConfirmed = monthAll.Count(a => a.Status == AppointmentStatus.Confirmed),
            MonthMissed = monthAll.Count(a => a.Status == AppointmentStatus.Missed),
            MonthCancelled = monthAll.Count(a => a.Status == AppointmentStatus.Cancelled),
            PendingDoctorApprovals = approvals.Initial,
            PendingDocumentReplacements = approvals.Replacements,
            PendingChangeRequests = changes.Pending,
            SupportAwaitingReply = support,
            MonthlyRevenue = monthlyRev,
            RevenueBySpecialty = specRev,
            Appointments = recentAppts
        };

        return View(vm);
    }
}
