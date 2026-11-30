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
            // Everything is computed in SQL: only the last message and the unread count of each thread are read
            var rows = await _dbContext.ChatThreads
                .AsNoTracking()
                .Where(t => t.PatientId == userId || t.DoctorId == userId)
                .Select(t => new
                {
                    t.ChatThreadId,
                    t.CreatedAtUtc,
                    IsPatient = t.PatientId == userId,
                    // The other party: the doctor for a patient, the patient for a doctor (one CASE per column)
                    OtherId = t.PatientId == userId ? t.Doctor.User.Id : t.Patient.User.Id,
                    OtherName = t.PatientId == userId ? t.Doctor.User.FullName : t.Patient.User.FullName,
                    OtherIsActive = t.PatientId == userId ? t.Doctor.User.IsActive : t.Patient.User.IsActive,
                    OtherPhotoKey = t.PatientId == userId ? t.Doctor.User.ProfilePhotoStorageKey : t.Patient.User.ProfilePhotoStorageKey,
                    Last = t.Messages
                        .OrderByDescending(m => m.SentAtUtc)
                        .Select(m => new { m.Text, m.OriginalFileName, m.SentAtUtc })
                        .FirstOrDefault(),
                    Unread = t.Messages.Count(m => m.SenderUserId != userId && !m.IsRead)
                })
                .ToListAsync(cancellationToken);

            return rows
                .Select(r => new ChatThreadSummaryDto
                {
                    ChatThreadId = r.ChatThreadId,
                    OtherPartyName = r.OtherName,
                    OtherPartyIsActive = r.OtherIsActive,
                    OtherPartyUserId = r.OtherId,
                    OtherPartyIsDoctor = r.IsPatient,
                    OtherPartyHasPhoto = !string.IsNullOrEmpty(r.OtherPhotoKey),
                    LastMessagePreview = r.Last is null
                        ? null
                        : (!string.IsNullOrWhiteSpace(r.Last.Text) ? r.Last.Text : $"[Attachment: {r.Last.OriginalFileName}]"),
                    LastMessageAtUtc = r.Last?.SentAtUtc ?? r.CreatedAtUtc,
                    UnreadCount = r.Unread
                })
                .OrderByDescending(x => x.LastMessageAtUtc)
                .ToList();
        }

        public async Task<ChatThreadDetailsDto?> GetThreadDetailsAsync(
            Guid threadId,
            string userId,
            int messageLimit = MessagePaging.PageSize,
            CancellationToken cancellationToken = default)
        {
            messageLimit = MessagePaging.Normalize(messageLimit);

            // The thread and both parties, without the messages
            var thread = await _dbContext.ChatThreads
                .AsNoTracking()
                .Include(t => t.Patient).ThenInclude(p => p.User)
                .Include(t => t.Doctor).ThenInclude(d => d.User)
                .Include(t => t.Doctor).ThenInclude(d => d.Specialty)
                .FirstOrDefaultAsync(t => t.ChatThreadId == threadId && (t.PatientId == userId || t.DoctorId == userId), cancellationToken);

            if (thread is null)
                return null;

            // The latest messageLimit messages (+1 to know whether older ones exist), then oldest first
            var latest = await _dbContext.ChatMessages
                .AsNoTracking()
                .Where(m => m.ChatThreadId == threadId)
                .OrderByDescending(m => m.SentAtUtc)
                .Take(messageLimit + 1)
                .Select(m => new ChatMessageDto
                {
                    ChatMessageId = m.ChatMessageId,
                    ChatThreadId = m.ChatThreadId,
                    SenderUserId = m.SenderUserId,
                    SenderName = m.SenderUser.FullName,
                    IsMine = m.SenderUserId == userId,
                    Text = m.Text,
                    HasAttachment = m.AttachmentStorageKey != null && m.AttachmentStorageKey != "",
                    OriginalFileName = m.OriginalFileName,
                    FileSizeBytes = m.FileSizeBytes,
                    IsRead = m.IsRead,
                    SentAtUtc = m.SentAtUtc
                })
                .ToListAsync(cancellationToken);

            var hasEarlier = latest.Count > messageLimit;
            var messages = latest.Take(messageLimit).OrderBy(m => m.SentAtUtc).ToList();

            bool isPatient = thread.PatientId == userId;
            var otherUser = isPatient ? thread.Doctor.User : thread.Patient.User;

            return new ChatThreadDetailsDto
            {
                ChatThreadId = thread.ChatThreadId,
                HasEarlierMessages = hasEarlier,
                MessageLimit = messageLimit,
                OtherPartyUserId = otherUser.Id,
                OtherPartyName = otherUser.FullName,
                OtherPartyHasPhoto = !string.IsNullOrEmpty(otherUser.ProfilePhotoStorageKey),
                OtherPartySpecialtyEn = isPatient ? thread.Doctor.Specialty.NameEn : null,
                OtherPartySpecialtyAr = isPatient ? thread.Doctor.Specialty.NameAr : null,
                CreatedAtUtc = thread.CreatedAtUtc,
                PatientAge = isPatient ? null : AgeOn(thread.Patient.DateOfBirth, MVC.BLL.Common.CairoTime.Now(DateTimeOffset.UtcNow)),
                PatientGender = isPatient ? null : thread.Patient.Gender,
                // حسب القاعدة: لو أي طرف IsActive=false الإرسال والاستقبال يقفوا مع بقاء السجل
                CanSend = thread.Patient.User.IsActive && thread.Doctor.User.IsActive,
                Messages = messages
            };
        }

        private static int AgeOn(DateOnly birth, DateTime today)
        {
            var age = today.Year - birth.Year;
            if (DateOnly.FromDateTime(today) < birth.AddYears(age)) age--;
            return Math.Max(0, age);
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

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // The message wasn't saved: delete the attachment so no orphan file stays on the server
                if (storageKey is not null)
                    _fileStorage.Delete(storageKey);
                throw;
            }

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
                FileSizeBytes = message.FileSizeBytes,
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