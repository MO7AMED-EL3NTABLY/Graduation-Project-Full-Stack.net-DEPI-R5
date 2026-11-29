using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.DAL.Entities.Accounts;
using MVC.PL.Security;

namespace MVC.PL.Areas.Patient.Controllers
{
    // Module 4 - the patient's Medical profile (Figma P09)
    // /Patient/MedicalProfile?scanOrderId=... opens the upload dialog for that order
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    [AutoValidateAntiforgeryToken]
    public class MedicalProfileController : Controller
    {
        private readonly IMedicalProfileService _profile;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public MedicalProfileController(IMedicalProfileService profile, UserManager<ApplicationUser> users, IStringLocalizer<SharedResource> localizer)
        {
            _profile = profile;
            _users = users;
            L = localizer;
        }

        private string PatientId => _users.GetUserId(User)!;

        [HttpGet]
        public async Task<IActionResult> Index(Guid? scanOrderId)
        {
            var model = await _profile.GetAsync(PatientId);
            if (model is null)
                return NotFound();
            ViewData["ScanOrderId"] = scanOrderId;
            return View(model);
        }

        [HttpPost]
        public async Task<IActionResult> Share(bool share)
        {
            var result = await _profile.SetSharingAsync(PatientId, share);
            this.FlashResult(result, share ? "Your medical profile is now shared with your doctors." : "Your medical profile is no longer shared.", L);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [RequestSizeLimit(11 * 1024 * 1024)]
        public async Task<IActionResult> Upload(IFormFile? file, Guid? scanOrderId)
        {
            var result = await _profile.UploadAsync(PatientId, await file.ToFileUploadAsync(), scanOrderId);
            this.FlashResult(result, "Your document was uploaded.", L);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _profile.DeleteAsync(PatientId, id);
            this.FlashResult(result, "The document was deleted.", L);
            return RedirectToAction(nameof(Index));
        }
    }
}
