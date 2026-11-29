using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Entities.Accounts;

namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
public class ReviewsController : Controller
{
    private readonly IReviewService _reviews;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _env;

    public ReviewsController(
        IReviewService reviews,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment env)
    {
        _reviews = reviews;
        _userManager = userManager;
        _env = env;
    }

    // /Patient/Reviews/Rate?doctorId=...
    public async Task<IActionResult> Rate(string doctorId)
    {
        var patientId = await GetPatientIdAsync();
        if (patientId is null) return Challenge();

        var context = await _reviews.GetRateContextAsync(patientId, doctorId);
        if (context is null) return NotFound();

        return View(context);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string doctorId, int rating)
    {
        var patientId = await GetPatientIdAsync();
        if (patientId is null) return Challenge();

        var result = await _reviews.SaveRatingAsync(patientId, doctorId, rating);

        if (result.Success)
            TempData["Success"] = "Thank you! Your rating was saved.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Rate), new { doctorId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string doctorId)
    {
        var patientId = await GetPatientIdAsync();
        if (patientId is null) return Challenge();

        var result = await _reviews.DeleteRatingAsync(patientId, doctorId);

        if (result.Success)
            TempData["Success"] = "Your rating was removed.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Rate), new { doctorId });
    }

    private async Task<string?> GetPatientIdAsync()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is not null) return id;

        // TEMPORARY: until the login module is ready, use the test patient (development only)
        if (_env.IsDevelopment())
        {
            var testPatient = await _userManager.FindByEmailAsync("patient@medicare.test");
            return testPatient?.Id;
        }

        return null;
    }
}