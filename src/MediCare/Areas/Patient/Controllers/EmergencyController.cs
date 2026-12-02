using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.Security;
using MVC.PL.ViewModels.AI;
using System.Security.Claims;

namespace MVC.PL.Areas.Patient.Controllers
{
    // Module 8 - Emergency Assistant (Figma P11). A separate temporary chat with its own rate limit
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    public class EmergencyController : Controller
    {
        private readonly IEmergencyAIService _emergency;
        private readonly IStringLocalizer<SharedResource> L;

        public EmergencyController(IEmergencyAIService emergency, IStringLocalizer<SharedResource> localizer)
        {
            _emergency = emergency;
            L = localizer;
        }

        [HttpGet]
        public IActionResult Index() =>
            View(new EmergencyViewModel
            {
                UserInitials = AIPageHelpers.Initials(User),
                RequestsPerHour = AIRateLimiting.EmergencyPerHour
            });

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(AIRateLimiting.EmergencyPolicy)]
        public async Task<IActionResult> Send([FromBody] EmergencyChatRequestDto? request, CancellationToken cancellationToken)
        {
            if (request is null)
                return BadRequest(new { error = L["Something went wrong. Please try again."].Value });

            var patientId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var result = await _emergency.SendAsync(patientId, request, AIPageHelpers.UiLanguage(), cancellationToken);
            if (!result.Succeeded)
                return BadRequest(new { error = string.Join(" ", result.Errors.Select(e => L[e].Value)) });

            var r = result.Value!;
            return Ok(new
            {
                firstSentence = r.FirstSentence,
                steps = r.Steps,
                dangerSigns = r.DangerSigns,
                conditions = r.ConditionsConsidered
            });
        }
    }
}
