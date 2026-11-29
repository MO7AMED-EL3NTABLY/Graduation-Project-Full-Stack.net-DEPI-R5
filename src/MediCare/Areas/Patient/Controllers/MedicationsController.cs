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
    // Module 4 - the patient's dose schedule (Figma P08): /Patient/Medications?date=2026-11-28
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    [AutoValidateAntiforgeryToken]
    public class MedicationsController : Controller
    {
        private readonly IMedicationService _medications;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IStringLocalizer<SharedResource> L;

        public MedicationsController(IMedicationService medications, UserManager<ApplicationUser> users, IStringLocalizer<SharedResource> localizer)
        {
            _medications = medications;
            _users = users;
            L = localizer;
        }

        private string PatientId => _users.GetUserId(User)!;

        [HttpGet]
        public async Task<IActionResult> Index(DateOnly? date) =>
            View(await _medications.GetDayAsync(PatientId, date));

        [HttpPost]
        public async Task<IActionResult> Taken(Guid id, DateOnly? date)
        {
            var result = await _medications.MarkTakenAsync(PatientId, id);
            if (!result.Succeeded)
                this.FlashResult(result, string.Empty, L);
            return RedirectToAction(nameof(Index), new { date = date?.ToString("yyyy-MM-dd") });
        }
    }
}
