using MVC.BLL.DTOs.Support;

namespace MVC.BLL.Interfaces
{
    // عقد الدعم الفني (Module 6 - Support)
    public interface ISupportService
    {
        // للمريض أو الدكتور: فتح أو جلب محادثته الدائمة الوحيدة مع الدعم
        // (آخر messageLimit رسالة بس - MessagePaging)
        Task<SupportConversationDetailsDto> GetOrCreateUserConversationAsync(
            string userId,
            int messageLimit = MVC.BLL.Common.MessagePaging.PageSize,
            CancellationToken cancellationToken = default);

        // للأدمن: قائمة كل محادثات الدعم مرتبة بآخر نشاط
        Task<IReadOnlyList<SupportConversationSummaryDto>> GetAllConversationsForAdminAsync(
            CancellationToken cancellationToken = default);

        // للأدمن: تفاصيل محادثة دعم معينة
        Task<SupportConversationDetailsDto?> GetConversationByIdForAdminAsync(
            Guid conversationId,
            int messageLimit = MVC.BLL.Common.MessagePaging.PageSize,
            CancellationToken cancellationToken = default);

        // هل المستخدم ده يقدر يفتح المحادثة؟ (صاحبها أو أدمن) - بيستخدمها الـ SupportHub قبل ما يدخله الـ Group
        Task<bool> CanAccessConversationAsync(
            Guid conversationId,
            string userId,
            bool isAdmin,
            CancellationToken cancellationToken = default);

        // للأدمن: عدد المحادثات اللي آخر رسالة فيها من المريض/الدكتور (مستنية رد) - لجرس الأدمن
        Task<int> CountAwaitingReplyAsync(CancellationToken cancellationToken = default);

        // إرسال رسالة (التحقق من الهوية والـ Role يتم هنا من الـ Auth فقط)
        Task<string?> SendMessageAsync(
            Guid conversationId,
            string senderUserId,
            bool isAdmin,
            string text,
            CancellationToken cancellationToken = default);
    }
}