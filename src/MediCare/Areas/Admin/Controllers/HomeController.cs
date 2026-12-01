using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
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

    public HomeController(
        IDoctorApprovalService approvals,
        IProfileChangeRequestService changeRequests,
        ISupportService support,
        IAdminAppointmentService appointments)
    {
        _approvals = approvals;
        _changeRequests = changeRequests;
        _support = support;
        _appointments = appointments;
    }

    public async Task<IActionResult> Index()
    {
        var approvals = await _approvals.GetCountsAsync();
        var changes = await _changeRequests.GetCountsAsync();
        var support = await _support.CountAwaitingReplyAsync();
        var appointments = await _appointments.SearchAsync(new AdminAppointmentFilterDto { Page = 1, PageSize = 5 });

        var vm = new AdminDashboardViewModel
        {
            PendingDoctorApprovals = approvals.Initial,
            PendingDocumentReplacements = approvals.Replacements,
            PendingChangeRequests = changes.Pending,
            SupportAwaitingReply = support,
            Appointments = appointments
        };

        return View(vm);
    }
}