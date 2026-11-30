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

    // /Doctor/ShiftQueue
    public async Task<IActionResult> Index()
    {
        var doctorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (doctorId is null) return Challenge();

        var queue = await _queueService.GetTodayQueueAsync(doctorId);
        return View(queue);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(Guid id)
    {
        var doctorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (doctorId is null) return Challenge();

        var (success, error) = await _queueService.CompleteAsync(doctorId, id);

        if (success)
            TempData["Success"] = "Visit marked as completed.";
        else
            TempData["Error"] = error;

        return RedirectToAction(nameof(Index));
    }
}