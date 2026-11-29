using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

namespace MVC.PL.Controllers
{
    // يخدم المريض (/Patient/Support) والدكتور (/Doctor/Support)
    [Authorize(Roles = AppRoles.Patient + "," + AppRoles.Doctor)]
    [Route("{area:regex(^(Patient|Doctor)$)}/Support")]
    [Route("Support")]
    public class SupportController : Controller
    {
        private readonly ISupportService _supportService;
        private readonly IConfiguration _configuration;

        public SupportController(ISupportService supportService, IConfiguration configuration)
        {
            _supportService = supportService;
            _configuration = configuration;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var conversation = await _supportService.GetOrCreateUserConversationAsync(GetUserId(), cancellationToken);

            // بيانات Call Us و Email Us من الإعدادات (مش من الداتابيز)
            ViewBag.SupportPhone = _configuration["SupportContact:Phone"] ?? "+20 100 000 0000";
            ViewBag.SupportEmail = _configuration["SupportContact:Email"] ?? "support@medicare.com";
            ViewBag.CurrentArea = GetCurrentArea();

            return View("~/Views/Support/Index.cshtml", conversation);
        }

        [HttpPost("Send")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(Guid conversationId, string text, CancellationToken cancellationToken)
        {
            var error = await _supportService.SendMessageAsync(
                conversationId,
                GetUserId(),
                isAdmin: false,
                text,
                cancellationToken);

            if (error is not null)
                TempData["SupportError"] = error;

            return Redirect($"/{GetCurrentArea()}/Support");
        }

        private string GetUserId()
            => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();

        private string GetCurrentArea()
            => User.IsInRole(AppRoles.Doctor) ? AppRoles.Doctor : AppRoles.Patient;
    }
}