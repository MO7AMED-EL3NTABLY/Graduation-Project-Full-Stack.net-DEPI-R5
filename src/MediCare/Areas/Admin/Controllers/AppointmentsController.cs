using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Enums;
using MVC.PL.ViewModels.Booking;

using Microsoft.Extensions.Localization;
using MVC.PL.Security;
namespace MVC.PL.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.Admin)]
public class AppointmentsController : Controller
{
    private readonly IAdminAppointmentService _service;
    private readonly IStringLocalizer<SharedResource> L;

    public AppointmentsController(IAdminAppointmentService service, IStringLocalizer<SharedResource> localizer)
    {
        _service = service;
        L = localizer;
    }

    // /Admin/Appointments
    public async Task<IActionResult> Index(string? search, AppointmentStatus? status, DateOnly? date, int page = 1)
    {
        var result = await _service.SearchAsync(new AdminAppointmentFilterDto
        {
            Search = search,
            Status = status,
            Date = date,
            Page = page
        });

        return View(new AdminAppointmentsViewModel
        {
            Result = result,
            Search = search,
            Status = status,
            Date = date
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (adminId is null) return Challenge();

        var result = await _service.CancelAsync(id, adminId, reason);
        if (result.Success)
            this.Flash(L["Appointment cancelled."]);
        else
            this.Flash(L[result.Error!], success: false);

        return RedirectToAction(nameof(Index));
    }
}