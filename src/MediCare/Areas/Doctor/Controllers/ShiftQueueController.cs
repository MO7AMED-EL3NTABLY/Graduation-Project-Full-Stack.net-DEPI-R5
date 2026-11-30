using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Entities.Accounts;

namespace MVC.PL.Areas.Doctor.Controllers;

[Area("Doctor")]
public class ShiftQueueController : Controller
{
    private readonly IDoctorQueueService _queueService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _env;

    public ShiftQueueController(
        IDoctorQueueService queueService,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment env)
    {
        _queueService = queueService;
        _userManager = userManager;
        _env = env;
    }

    // /Doctor/ShiftQueue
    public async Task<IActionResult> Index()
    {
        var doctorId = await GetDoctorIdAsync();
        if (doctorId is null) return Challenge();

        var queue = await _queueService.GetTodayQueueAsync(doctorId);
        return View(queue);
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(Guid id)
    {
        var doctorId = await GetDoctorIdAsync();
        if (doctorId is null) return Challenge();

        var (success, error) = await _queueService.CompleteAsync(doctorId, id);

        if (success)
            TempData["Success"] = "Visit marked as completed.";
        else
            TempData["Error"] = error;

        return RedirectToAction(nameof(Index));
    }

    private async Task<string?> GetDoctorIdAsync()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is not null) return id;

        // TEMPORARY: until the login module is ready, use the test doctor (development only)
        if (_env.IsDevelopment())
        {
            var testDoctor = await _userManager.FindByEmailAsync("dr.ahmed@medicare.test");
            return testDoctor?.Id;
        }

        return null;
    }
}