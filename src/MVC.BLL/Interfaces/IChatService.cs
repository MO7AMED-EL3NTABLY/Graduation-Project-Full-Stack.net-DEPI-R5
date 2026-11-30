using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Chat;

namespace MVC.BLL.Interfaces
{
    // عقد شات الدكتور والمريض (Module 5)
    public interface IChatService
    {
        // لعضو 3: يناديها عند تحويل أول حجز إلى Completed لإنشاء المحادثة الدائمة تلقائياً
        Task<Guid> EnsureThreadAfterCompletedAppointmentAsync(
            string patientId,
            string doctorId,
            bool saveChanges = true,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ChatThreadSummaryDto>> GetUserThreadsAsync(
            string userId,
            CancellationToken cancellationToken = default);

        // Only the latest messageLimit messages are loaded (MessagePaging)
        Task<ChatThreadDetailsDto?> GetThreadDetailsAsync(
            Guid threadId,
            string userId,
            int messageLimit = MVC.BLL.Common.MessagePaging.PageSize,
            CancellationToken cancellationToken = default);

        Task<(ChatMessageDto? Message, string? RecipientUserId, string? Error)> SendMessageAsync(
            string senderUserId,
            SendChatMessageDto dto,
            CancellationToken cancellationToken = default);

        Task<int> MarkThreadMessagesAsReadAsync(
            Guid threadId,
            string readerUserId,
            CancellationToken cancellationToken = default);

        Task<bool> IsParticipantAsync(
            Guid threadId,
            string userId,
            CancellationToken cancellationToken = default);

        Task<StoredFile?> GetAttachmentAsync(
            Guid messageId,
            string requesterUserId,
            CancellationToken cancellationToken = default);
    }
}