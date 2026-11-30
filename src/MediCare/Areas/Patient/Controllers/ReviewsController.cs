using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Roles = AppRoles.Patient)]
public class ReviewsController : Controller
{
    private readonly IReviewService _reviews;

    public ReviewsController(IReviewService reviews)
    {
        _reviews = reviews;
    }

    // /Patient/Reviews/Rate?doctorId=...
    public async Task<IActionResult> Rate(string doctorId)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var context = await _reviews.GetRateContextAsync(patientId, doctorId);
        if (context is null) return NotFound();

        return View(context);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string doctorId, int rating)
    {
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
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
        var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (patientId is null) return Challenge();

        var result = await _reviews.DeleteRatingAsync(patientId, doctorId);

        if (result.Success)
            TempData["Success"] = "Your rating was removed.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Rate), new { doctorId });
    }
}