using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Enums;
using MVC.PL.ViewModels;

namespace MVC.PL.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.Admin)]
public class AppointmentsController : Controller
{
    private readonly IAdminAppointmentService _service;

    public AppointmentsController(IAdminAppointmentService service)
    {
        _service = service;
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
            TempData["Success"] = "Appointment cancelled.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Index));
    }
}