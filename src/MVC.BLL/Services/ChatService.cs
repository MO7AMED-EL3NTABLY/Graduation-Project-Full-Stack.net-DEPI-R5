using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Chat;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Chat;
using MVC.DAL.Enums;

namespace MVC.BLL.Services
{
    public class ChatService : IChatService
    {
        private readonly MediCareDbContext _dbContext;
        private readonly IFileStorage _fileStorage;
        private readonly INotificationService _notificationService;

        public ChatService(
            MediCareDbContext dbContext,
            IFileStorage fileStorage,
            INotificationService notificationService)
        {
            _dbContext = dbContext;
            _fileStorage = fileStorage;
            _notificationService = notificationService;
        }

        public async Task<Guid> EnsureThreadAfterCompletedAppointmentAsync(
            string patientId,
            string doctorId,
            bool saveChanges = true,
            CancellationToken cancellationToken = default)
        {
            var existingId = await _dbContext.ChatThreads
                .AsNoTracking()
                .Where(t => t.PatientId == patientId && t.DoctorId == doctorId)
                .Select(t => (Guid?)t.ChatThreadId)
                .FirstOrDefaultAsync(cancellationToken);

            if (existingId.HasValue)
                return existingId.Value;

            var thread = new ChatThread
            {
                PatientId = patientId,
                DoctorId = doctorId,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };

            _dbContext.ChatThreads.Add(thread);

            if (saveChanges)
                await _dbContext.SaveChangesAsync(cancellationToken);

            return thread.ChatThreadId;
        }

        public async Task<IReadOnlyList<ChatThreadSummaryDto>> GetUserThreadsAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            var threads = await _dbContext.ChatThreads
                .AsNoTracking()
                .Include(t => t.Patient).ThenInclude(p => p.User)
                .Include(t => t.Doctor).ThenInclude(d => d.User)
                .Include(t => t.Messages)
                .Where(t => t.PatientId == userId || t.DoctorId == userId)
                .ToListAsync(cancellationToken);

            return threads
                .Select(t =>
                {
                    bool isPatient = t.PatientId == userId;
                    var otherUser = isPatient ? t.Doctor.User : t.Patient.User;
                    var lastMsg = t.Messages.OrderByDescending(m => m.SentAtUtc).FirstOrDefault();

                    return new ChatThreadSummaryDto
                    {
                        ChatThreadId = t.ChatThreadId,
                        OtherPartyName = otherUser.FullName,
                        OtherPartyIsActive = otherUser.IsActive,
                        LastMessagePreview = lastMsg is null
                            ? null
                            : (!string.IsNullOrWhiteSpace(lastMsg.Text) ? lastMsg.Text : $"[Attachment: {lastMsg.OriginalFileName}]"),
                        LastMessageAtUtc = lastMsg?.SentAtUtc ?? t.CreatedAtUtc,
                        UnreadCount = t.Messages.Count(m => m.SenderUserId != userId && !m.IsRead)
                    };
                })
                .OrderByDescending(x => x.LastMessageAtUtc)
                .ToList();
        }

        public async Task<ChatThreadDetailsDto?> GetThreadDetailsAsync(
            Guid threadId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var thread = await _dbContext.ChatThreads
                .AsNoTracking()
                .Include(t => t.Patient).ThenInclude(p => p.User)
                .Include(t => t.Doctor).ThenInclude(d => d.User)
                .Include(t => t.Messages).ThenInclude(m => m.SenderUser)
                .FirstOrDefaultAsync(t => t.ChatThreadId == threadId && (t.PatientId == userId || t.DoctorId == userId), cancellationToken);

            if (thread is null)
                return null;

            bool isPatient = thread.PatientId == userId;
            var otherUser = isPatient ? thread.Doctor.User : thread.Patient.User;

            return new ChatThreadDetailsDto
            {
                ChatThreadId = thread.ChatThreadId,
                OtherPartyUserId = otherUser.Id,
                OtherPartyName = otherUser.FullName,
                // حسب القاعدة: لو أي طرف IsActive=false الإرسال والاستقبال يقفوا مع بقاء السجل
                CanSend = thread.Patient.User.IsActive && thread.Doctor.User.IsActive,
                Messages = thread.Messages
                    .OrderBy(m => m.SentAtUtc)
                    .Select(m => new ChatMessageDto
                    {
                        ChatMessageId = m.ChatMessageId,
                        ChatThreadId = m.ChatThreadId,
                        SenderUserId = m.SenderUserId,
                        SenderName = m.SenderUser.FullName,
                        IsMine = m.SenderUserId == userId,
                        Text = m.Text,
                        HasAttachment = !string.IsNullOrEmpty(m.AttachmentStorageKey),
                        OriginalFileName = m.OriginalFileName,
                        IsRead = m.IsRead,
                        SentAtUtc = m.SentAtUtc
                    })
                    .ToList()
            };
        }

        public async Task<(ChatMessageDto? Message, string? RecipientUserId, string? Error)> SendMessageAsync(
            string senderUserId,
            SendChatMessageDto dto,
            CancellationToken cancellationToken = default)
        {
            var text = string.IsNullOrWhiteSpace(dto.Text) ? null : dto.Text.Trim();
            if (text is null && dto.Attachment is null)
                return (null, null, "Message must contain text, an attachment, or both.");

            var thread = await _dbContext.ChatThreads
                .Include(t => t.Patient).ThenInclude(p => p.User)
                .Include(t => t.Doctor).ThenInclude(d => d.User)
                .FirstOrDefaultAsync(t => t.ChatThreadId == dto.ChatThreadId, cancellationToken);

            if (thread is null || (thread.PatientId != senderUserId && thread.DoctorId != senderUserId))
                return (null, null, "You are not authorized to participate in this conversation.");

            if (!thread.Patient.User.IsActive || !thread.Doctor.User.IsActive)
                return (null, null, "Messaging is disabled while either account is inactive.");

            string? storageKey = null;
            string? originalFileName = null;
            string? contentType = null;
            long? fileSize = null;

            if (dto.Attachment is not null)
            {
                var validationError = FileRules.ValidateDocument(dto.Attachment);
                if (validationError is not null)
                    return (null, null, validationError);

                storageKey = await _fileStorage.SaveAsync(dto.Attachment, "chat");
                originalFileName = Path.GetFileName(dto.Attachment.FileName);
                contentType = FileRules.ContentTypeFor(originalFileName);
                fileSize = dto.Attachment.Length;
            }

            var message = new ChatMessage
            {
                ChatThreadId = thread.ChatThreadId,
                SenderUserId = senderUserId,
                Text = text,
                AttachmentStorageKey = storageKey,
                OriginalFileName = originalFileName,
                ContentType = contentType,
                FileSizeBytes = fileSize,
                IsRead = false,
                SentAtUtc = DateTimeOffset.UtcNow
            };

            _dbContext.ChatMessages.Add(message);

            bool senderIsPatient = thread.PatientId == senderUserId;
            var senderName = senderIsPatient ? thread.Patient.User.FullName : thread.Doctor.User.FullName;
            var recipientUserId = senderIsPatient ? thread.DoctorId : thread.PatientId;

            await _notificationService.CreateAsync(new CreateNotificationDto
            {
                UserId = recipientUserId,
                EventType = NotificationEventType.ChatMessageReceived,
                Title = $"New message from {senderName}",
                Body = text ?? $"Sent an attachment: {originalFileName}",
                ChatThreadId = thread.ChatThreadId
            }, saveChanges: false, cancellationToken: cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);

            var resultDto = new ChatMessageDto
            {
                ChatMessageId = message.ChatMessageId,
                ChatThreadId = message.ChatThreadId,
                SenderUserId = senderUserId,
                SenderName = senderName,
                IsMine = true,
                Text = message.Text,
                HasAttachment = !string.IsNullOrEmpty(message.AttachmentStorageKey),
                OriginalFileName = message.OriginalFileName,
                IsRead = message.IsRead,
                SentAtUtc = message.SentAtUtc
            };

            return (resultDto, recipientUserId, null);
        }

        public async Task<int> MarkThreadMessagesAsReadAsync(
            Guid threadId,
            string readerUserId,
            CancellationToken cancellationToken = default)
        {
            var isParticipant = await IsParticipantAsync(threadId, readerUserId, cancellationToken);
            if (!isParticipant)
                return 0;

            var unread = await _dbContext.ChatMessages
                .Where(m => m.ChatThreadId == threadId && m.SenderUserId != readerUserId && !m.IsRead)
                .ToListAsync(cancellationToken);

            if (unread.Count == 0)
                return 0;

            foreach (var msg in unread)
                msg.IsRead = true;

            await _dbContext.SaveChangesAsync(cancellationToken);
            return unread.Count;
        }

        public Task<bool> IsParticipantAsync(
            Guid threadId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            return _dbContext.ChatThreads
                .AsNoTracking()
                .AnyAsync(t => t.ChatThreadId == threadId && (t.PatientId == userId || t.DoctorId == userId), cancellationToken);
        }

        public async Task<StoredFile?> GetAttachmentAsync(
            Guid messageId,
            string requesterUserId,
            CancellationToken cancellationToken = default)
        {
            var message = await _dbContext.ChatMessages
                .AsNoTracking()
                .Include(m => m.ChatThread)
                .FirstOrDefaultAsync(m => m.ChatMessageId == messageId, cancellationToken);

            if (message is null || string.IsNullOrEmpty(message.AttachmentStorageKey))
                return null;

            if (message.ChatThread.PatientId != requesterUserId && message.ChatThread.DoctorId != requesterUserId)
                return null;

            var stream = _fileStorage.OpenRead(message.AttachmentStorageKey);
            if (stream is null)
                return null;

            return new StoredFile(
                stream,
                message.ContentType ?? FileRules.ContentTypeFor(message.AttachmentStorageKey),
                message.OriginalFileName ?? "attachment");
        }
    }
}