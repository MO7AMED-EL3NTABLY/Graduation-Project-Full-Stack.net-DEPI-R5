using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Localization;
using MVC.BLL.DTOs.Support;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.Hubs;
using MVC.PL.Security;

namespace MVC.PL.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = AppRoles.Admin)]
    public class SupportInboxController : Controller
    {
        private readonly ISupportService _supportService;
        private readonly IHubContext<SupportHub> _hub;
        private readonly IStringLocalizer<SharedResource> L;

        public SupportInboxController(
            ISupportService supportService,
            IHubContext<SupportHub> hub,
            IStringLocalizer<SharedResource> localizer)
        {
            _supportService = supportService;
            _hub = hub;
            L = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid? conversationId, string? role, int? limit, CancellationToken cancellationToken)
        {
            IEnumerable<SupportConversationSummaryDto> all = await _supportService.GetAllConversationsForAdminAsync(cancellationToken);

            // Tabs from Figma A07: All / Patients / Doctors
            if (role is AppRoles.Patient or AppRoles.Doctor)
                all = all.Where(c => c.OwnerRole == role);
            var conversations = all.ToList();
            ViewBag.RoleFilter = role is AppRoles.Patient or AppRoles.Doctor ? role : null;
            var activeId = conversationId ?? conversations.FirstOrDefault()?.SupportConversationId;

            SupportConversationDetailsDto? active = null;
            if (activeId.HasValue)
                active = await _supportService.GetConversationByIdForAdminAsync(activeId.Value, MVC.BLL.Common.MessagePaging.Normalize(limit), cancellationToken);

            ViewBag.Conversations = conversations;
            return View(active);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reply(Guid conversationId, string text, CancellationToken cancellationToken)
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();
            var error = await _supportService.SendMessageAsync(
                conversationId,
                adminId,
                isAdmin: true,
                text,
                cancellationToken);

            if (error is null)
            {
                var adminName = User.FindFirstValue(AppClaimsPrincipalFactory.FullNameClaim) ?? User.Identity?.Name ?? "";
                await SupportBroadcaster.BroadcastAsync(_hub, conversationId, adminName, isFromAdmin: true, text, cancellationToken);
            }

            if (Request.IsAjax())
                return Json(new { ok = error is null, error = error is null ? null : L[error].Value });

            if (error is not null)
                this.Flash(L[error], success: false);

            return RedirectToAction(nameof(Index), new { conversationId });
        }
    }
}