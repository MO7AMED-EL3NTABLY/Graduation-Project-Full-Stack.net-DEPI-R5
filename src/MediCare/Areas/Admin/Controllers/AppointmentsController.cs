using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs;
using MVC.BLL.Interfaces;
using MVC.DAL.Enums;
using MVC.PL.ViewModels;

namespace MVC.PL.Areas.Admin.Controllers;

[Area("Admin")]
// TODO: add [Authorize(Roles = "Admin")] when the login module is ready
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
}