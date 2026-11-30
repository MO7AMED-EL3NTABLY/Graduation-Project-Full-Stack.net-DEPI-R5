using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MVC.BLL.Interfaces;
using MVC.DAL.Constants;

namespace MVC.PL.Hubs
{
    // SignalR Hub لرسايل الدعم: الرسالة بتظهر عند الطرف التاني فورًا من غير Refresh
    // - صاحب المحادثة (مريض/دكتور) بيدخل Group المحادثة بتاعته بس
    // - الأدمن بيدخل Group الأدمنز (بيوصله كل جديد) + Group المحادثة المفتوحة قدامه
    [Authorize(Roles = AppRoles.Patient + "," + AppRoles.Doctor + "," + AppRoles.Admin)]
    public class SupportHub : Hub
    {
        public const string AdminsGroup = "support-admins";

        private readonly ISupportService _supportService;

        public SupportHub(ISupportService supportService)
        {
            _supportService = supportService;
        }

        public override async Task OnConnectedAsync()
        {
            if (Context.User?.IsInRole(AppRoles.Admin) == true)
                await Groups.AddToGroupAsync(Context.ConnectionId, AdminsGroup);

            await base.OnConnectedAsync();
        }

        public async Task JoinConversation(Guid conversationId)
        {
            var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                throw new HubException("Unauthorized.");

            var isAdmin = Context.User!.IsInRole(AppRoles.Admin);
            var allowed = await _supportService.CanAccessConversationAsync(conversationId, userId, isAdmin);
            if (!allowed)
                throw new HubException("Access denied to this conversation.");

            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(conversationId));
        }

        public static string GroupName(Guid conversationId) => $"support-{conversationId}";
    }
}
