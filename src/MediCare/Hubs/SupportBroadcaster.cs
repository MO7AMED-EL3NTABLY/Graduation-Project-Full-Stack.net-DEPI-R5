using Microsoft.AspNetCore.SignalR;

namespace MVC.PL.Hubs
{
    // بيبعت رسالة الدعم الجديدة لكل اللي فاتحين المحادثة + كل الأدمنز (عشان القائمة والجرس يتحدثوا)
    public static class SupportBroadcaster
    {
        public static Task BroadcastAsync(
            IHubContext<SupportHub> hub,
            Guid conversationId,
            string senderName,
            bool isFromAdmin,
            string text,
            CancellationToken cancellationToken = default)
        {
            var payload = new
            {
                conversationId,
                senderName,
                isFromAdmin,
                text = text.Trim(),
                sentAtUtc = DateTimeOffset.UtcNow
            };

            return hub.Clients
                .Groups(SupportHub.GroupName(conversationId), SupportHub.AdminsGroup)
                .SendAsync("SupportMessage", payload, cancellationToken);
        }

        // الفورم بيتبعت بـ fetch من الصفحة (من غير Reload)
        public static bool IsAjax(this Microsoft.AspNetCore.Http.HttpRequest request)
            => request.Headers.XRequestedWith == "XMLHttpRequest";
    }
}
