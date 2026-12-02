using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.Security;
using MVC.PL.ViewModels.AI;
using System.Globalization;
using System.Security.Claims;

namespace MVC.PL.Areas.Patient.Controllers
{
    // Module 8 - AI assistant (Figma P10): Ask AI on Medicine + AI Report Explanation in one temporary chat
    //   /Patient/AIAssistant                                   -> empty chat
    //   /Patient/AIAssistant?prescriptionMedicineId=...        -> Ask AI beside a prescribed medicine
    //   /Patient/AIAssistant?medicalDocumentId=...             -> Explain with AI on an uploaded report
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    public class AIAssistantController : Controller
    {
        private readonly IAIAssistantService _ai;
        private readonly IStringLocalizer<SharedResource> L;

        public AIAssistantController(IAIAssistantService ai, IStringLocalizer<SharedResource> localizer)
        {
            _ai = ai;
            L = localizer;
        }

        private string PatientId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        [HttpGet]
        public async Task<IActionResult> Index(Guid? prescriptionMedicineId, Guid? medicalDocumentId, CancellationToken cancellationToken)
        {
            var page = await _ai.GetPageAsync(PatientId, prescriptionMedicineId, medicalDocumentId, cancellationToken);
            if (page is null)
                return NotFound(); // The medicine or report isn't this patient's

            return View(new AIAssistantViewModel
            {
                Medicines = page.Medicines,
                Reports = page.Reports,
                StartMedicine = page.StartMedicine,
                StartReport = page.StartReport,
                UserInitials = AIPageHelpers.Initials(User),
                RequestsPerHour = AIRateLimiting.AssistantPerHour
            });
        }

        // Upload a new PDF report from the chat (fetch + FormData). It is saved in the medical profile
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(11 * 1024 * 1024)]
        public async Task<IActionResult> Upload(IFormFile? file, CancellationToken cancellationToken)
        {
            var result = await _ai.UploadReportAsync(PatientId, await file.ToFileUploadAsync(), cancellationToken);
            if (!result.Succeeded)
                return BadRequest(new { error = string.Join(" ", result.Errors.Select(e => L[e].Value)) });

            return Ok(new { id = result.Value!.MedicalDocumentId, name = result.Value.FileName });
        }

        // Called by the page with fetch (JSON). Nothing is saved
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(AIRateLimiting.AssistantPolicy)]
        public async Task<IActionResult> Send([FromBody] AIChatRequestDto? request, CancellationToken cancellationToken)
        {
            if (request is null)
                return BadRequest(new { error = L["Something went wrong. Please try again."].Value });

            var result = await _ai.SendAsync(PatientId, request, AIPageHelpers.UiLanguage(), cancellationToken);
            if (!result.Succeeded)
                return BadRequest(new { error = string.Join(" ", result.Errors.Select(e => L[e].Value)) });

            return Ok(new { reply = result.Value!.Reply });
        }
    }

    // Small helpers shared by the two AI pages
    internal static class AIPageHelpers
    {
        public static string UiLanguage() =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";

        // Same initials as the topbar avatar (_DashboardLayout)
        public static string Initials(ClaimsPrincipal user)
        {
            var fullName = user.FindFirst(AppClaimsPrincipalFactory.FullNameClaim)?.Value ?? user.Identity?.Name ?? "";
            return string.Concat(fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => p[0])).ToUpper();
        }
    }
}
