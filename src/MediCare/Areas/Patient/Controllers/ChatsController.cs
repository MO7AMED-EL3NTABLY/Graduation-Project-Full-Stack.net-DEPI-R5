using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Localization;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Chat;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;
using MVC.PL.Hubs;

using MVC.PL.Security;
namespace MVC.PL.Areas.Patient.Controllers
{
    [Area("Patient")]
    [Authorize(Roles = AppRoles.Patient)]
    public class ChatsController : Controller
    {
        private readonly IChatService _chatService;
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly IStringLocalizer<SharedResource> L;

        public ChatsController(IChatService chatService, IHubContext<ChatHub> hubContext, IStringLocalizer<SharedResource> localizer)
        {
            _chatService = chatService;
            _hubContext = hubContext;
            L = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid? threadId, int? limit, CancellationToken cancellationToken)
        {
            var userId = GetUserId();
            var threads = await _chatService.GetUserThreadsAsync(userId, cancellationToken);
            var activeId = threadId ?? threads.FirstOrDefault()?.ChatThreadId;

            ChatThreadDetailsDto? activeThread = null;
            if (activeId.HasValue)
            {
                var updated = await _chatService.MarkThreadMessagesAsReadAsync(activeId.Value, userId, cancellationToken);
                if (updated > 0)
                    await _hubContext.Clients.Group(ChatHub.GroupName(activeId.Value)).SendAsync("MessagesRead", activeId.Value, userId, cancellationToken);

                activeThread = await _chatService.GetThreadDetailsAsync(activeId.Value, userId, MessagePaging.Normalize(limit), cancellationToken);
            }

            ViewBag.Threads = threads;
            ViewBag.AreaName = AppRoles.Patient;
            return View("~/Views/Shared/Chat/Index.cshtml", activeThread);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(11 * 1024 * 1024)] // Attachment up to 10 MB (FileRules) + the text
        public async Task<IActionResult> Send(Guid threadId, string? text, IFormFile? attachment, CancellationToken cancellationToken)
        {
            FileUpload? upload = null;
            MemoryStream? ms = null;

            if (attachment is not null && attachment.Length > 0)
            {
                ms = new MemoryStream();
                await attachment.CopyToAsync(ms, cancellationToken);
                ms.Position = 0;
                upload = new FileUpload(ms, attachment.FileName, attachment.ContentType, attachment.Length);
            }

            using (ms)
            {
                var (message, _, error) = await _chatService.SendMessageAsync(
                    GetUserId(),
                    new SendChatMessageDto { ChatThreadId = threadId, Text = text, Attachment = upload },
                    cancellationToken);

                if (message is not null)
                    await _hubContext.Clients.Group(ChatHub.GroupName(threadId)).SendAsync("ReceiveMessage", message, cancellationToken);

                // Sent from the page with fetch: the message itself arrives through SignalR
                if (Request.IsAjax())
                    return Json(new { ok = error is null, error = error is null ? null : L[error].Value });

                if (error is not null)
                    this.Flash(L[error], success: false);
            }

            return RedirectToAction(nameof(Index), new { threadId });
        }

        [HttpGet]
        public async Task<IActionResult> Attachment(Guid messageId, CancellationToken cancellationToken)
        {
            var file = await _chatService.GetAttachmentAsync(messageId, GetUserId(), cancellationToken);
            if (file is null)
                return NotFound();

            return File(file.Content, file.ContentType, file.FileName);
        }

        private string GetUserId()
            => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();
    }
}