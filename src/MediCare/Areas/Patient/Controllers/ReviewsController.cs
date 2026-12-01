using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

using Microsoft.Extensions.Localization;
using MVC.PL.Security;
namespace MVC.PL.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Roles = AppRoles.Patient)]
public class ReviewsController : Controller
{
    private readonly IReviewService _reviews;
    private readonly IStringLocalizer<SharedResource> L;

    public ReviewsController(IReviewService reviews, IStringLocalizer<SharedResource> localizer)
    {
        _reviews = reviews;
        L = localizer;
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
            this.Flash(L["Thank you! Your rating was saved."]);
        else
            this.Flash(L[result.Error!], success: false);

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
            this.Flash(L["Your rating was removed."]);
        else
            this.Flash(L[result.Error!], success: false);

        return RedirectToAction(nameof(Rate), new { doctorId });
    }
}