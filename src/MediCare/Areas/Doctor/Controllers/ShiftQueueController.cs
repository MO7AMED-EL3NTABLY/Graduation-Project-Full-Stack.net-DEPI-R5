using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

namespace MVC.PL.Areas.Doctor.Controllers;

[Area("Doctor")]
[Authorize(Roles = AppRoles.Doctor)]
public class ShiftQueueController : Controller
{
    private readonly IDoctorQueueService _queueService;

    public ShiftQueueController(IDoctorQueueService queueService)
    {
        _queueService = queueService;
    }

    // /Doctor/ShiftQueue - today's queue. "Open visit" leads to the visit page, where a prescription
    // action (New / Renew / Finish) completes the appointment (Spec §7.7). There is no direct Complete.
    public async Task<IActionResult> Index()
    {
        var doctorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (doctorId is null) return Challenge();

        var queue = await _queueService.GetTodayQueueAsync(doctorId);
        return View(queue);
    }
}
