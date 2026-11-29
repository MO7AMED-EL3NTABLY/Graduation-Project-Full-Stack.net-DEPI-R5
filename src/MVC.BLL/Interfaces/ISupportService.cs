using MVC.BLL.DTOs.Support;

namespace MVC.BLL.Interfaces
{
    // عقد الدعم الفني (Module 6 - Support)
    public interface ISupportService
    {
        // للمريض أو الدكتور: فتح أو جلب محادثته الدائمة الوحيدة مع الدعم
        Task<SupportConversationDetailsDto> GetOrCreateUserConversationAsync(
            string userId,
            CancellationToken cancellationToken = default);

        // للأدمن: قائمة كل محادثات الدعم مرتبة بآخر نشاط
        Task<IReadOnlyList<SupportConversationSummaryDto>> GetAllConversationsForAdminAsync(
            CancellationToken cancellationToken = default);

        // للأدمن: تفاصيل محادثة دعم معينة
        Task<SupportConversationDetailsDto?> GetConversationByIdForAdminAsync(
            Guid conversationId,
            CancellationToken cancellationToken = default);

        // إرسال رسالة (التحقق من الهوية والـ Role يتم هنا من الـ Auth فقط)
        Task<string?> SendMessageAsync(
            Guid conversationId,
            string senderUserId,
            bool isAdmin,
            string text,
            CancellationToken cancellationToken = default);
    }
}