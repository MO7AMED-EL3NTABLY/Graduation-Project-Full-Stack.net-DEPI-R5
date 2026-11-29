using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

namespace MVC.PL.Hubs
{
    // SignalR Hub للشات الفوري بين المريض والدكتور (الأدمن ممنوع)
    [Authorize(Roles = AppRoles.Patient + "," + AppRoles.Doctor)]
    public class ChatHub : Hub
    {
        private readonly IChatService _chatService;

        public ChatHub(IChatService chatService)
        {
            _chatService = chatService;
        }

        public async Task JoinThread(Guid threadId)
        {
            var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                throw new HubException("Unauthorized.");

            var allowed = await _chatService.IsParticipantAsync(threadId, userId);
            if (!allowed)
                throw new HubException("Access denied to this conversation.");

            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(threadId));
        }

        public async Task MarkAsRead(Guid threadId)
        {
            var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return;

            var updated = await _chatService.MarkThreadMessagesAsReadAsync(threadId, userId);
            if (updated > 0)
            {
                await Clients.Group(GroupName(threadId))
                    .SendAsync("MessagesRead", threadId, userId);
            }
        }

        public static string GroupName(Guid threadId) => $"chat-{threadId}";
    }
}