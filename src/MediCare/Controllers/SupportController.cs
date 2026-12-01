using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Localization;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.Hubs;
using MVC.PL.Security;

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
        private readonly IHubContext<SupportHub> _hub;
        private readonly IStringLocalizer<SharedResource> L;

        public SupportController(
            ISupportService supportService,
            IConfiguration configuration,
            IHubContext<SupportHub> hub,
            IStringLocalizer<SharedResource> localizer)
        {
            _supportService = supportService;
            _configuration = configuration;
            _hub = hub;
            L = localizer;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index(int? limit, CancellationToken cancellationToken)
        {
            var conversation = await _supportService.GetOrCreateUserConversationAsync(GetUserId(), MVC.BLL.Common.MessagePaging.Normalize(limit), cancellationToken);

            // بيانات Call Us و Email Us من الإعدادات (مش من الداتابيز)
            ViewBag.SupportPhone = _configuration["SupportContact:Phone"] ?? "+20 100 000 0000";
            ViewBag.SupportEmail = _configuration["SupportContact:Email"] ?? "medicareweb01@gmail.com";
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

            if (error is null)
            {
                var senderName = User.FindFirstValue(AppClaimsPrincipalFactory.FullNameClaim) ?? User.Identity?.Name ?? "";
                await SupportBroadcaster.BroadcastAsync(_hub, conversationId, senderName, isFromAdmin: false, text, cancellationToken);
            }

            if (Request.IsAjax())
                return Json(new { ok = error is null, error = error is null ? null : L[error].Value });

            if (error is not null)
                this.Flash(L[error], success: false);

            return Redirect($"/{GetCurrentArea()}/Support");
        }

        private string GetUserId()
            => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();

        private string GetCurrentArea()
            => User.IsInRole(AppRoles.Doctor) ? AppRoles.Doctor : AppRoles.Patient;
    }
}