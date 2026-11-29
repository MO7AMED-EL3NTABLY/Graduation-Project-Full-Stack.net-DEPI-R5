using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC.BLL.DTOs.Support;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

namespace MVC.PL.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = AppRoles.Admin)]
    public class SupportInboxController : Controller
    {
        private readonly ISupportService _supportService;

        public SupportInboxController(ISupportService supportService)
        {
            _supportService = supportService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid? conversationId, CancellationToken cancellationToken)
        {
            var conversations = await _supportService.GetAllConversationsForAdminAsync(cancellationToken);
            var activeId = conversationId ?? conversations.FirstOrDefault()?.SupportConversationId;

            SupportConversationDetailsDto? active = null;
            if (activeId.HasValue)
                active = await _supportService.GetConversationByIdForAdminAsync(activeId.Value, cancellationToken);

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

            if (error is not null)
                TempData["SupportError"] = error;

            return RedirectToAction(nameof(Index), new { conversationId });
        }
    }
}