using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Notifications;
using MVC.BLL.DTOs.Support;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Support;
using MVC.DAL.Enums;

namespace MVC.BLL.Services
{
    public class SupportService : ISupportService
    {
        private readonly MediCareDbContext _dbContext;
        private readonly INotificationService _notificationService;

        public SupportService(
            MediCareDbContext dbContext,
            INotificationService notificationService)
        {
            _dbContext = dbContext;
            _notificationService = notificationService;
        }

        public async Task<SupportConversationDetailsDto> GetOrCreateUserConversationAsync(
            string userId,
            int messageLimit = MessagePaging.PageSize,
            CancellationToken cancellationToken = default)
        {
            var conversationId = await _dbContext.SupportConversations
                .Where(c => c.UserId == userId)
                .Select(c => (Guid?)c.SupportConversationId)
                .FirstOrDefaultAsync(cancellationToken);

            if (conversationId is null)
            {
                var conversation = new SupportConversation
                {
                    UserId = userId,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };

                _dbContext.SupportConversations.Add(conversation);
                try
                {
                    await _dbContext.SaveChangesAsync(cancellationToken);
                    conversationId = conversation.SupportConversationId;
                }
                catch (DbUpdateException)
                {
                    // طلبين في نفس اللحظة (تابتين مثلاً): الـ Unique Index على UserId رفض التاني
                    // المحادثة اتعملت فعلاً من الطلب الأول، فنكمل بيها
                    _dbContext.Entry(conversation).State = EntityState.Detached;
                    conversationId = await _dbContext.SupportConversations
                        .Where(c => c.UserId == userId)
                        .Select(c => c.SupportConversationId)
                        .FirstAsync(cancellationToken);
                }
            }

            return (await LoadDetailsAsync(conversationId.Value, messageLimit, cancellationToken))!;
        }

        public async Task<IReadOnlyList<SupportConversationSummaryDto>> GetAllConversationsForAdminAsync(
            CancellationToken cancellationToken = default)
        {
            // Computed in SQL: only the last message of each conversation is read
            var conversations = await _dbContext.SupportConversations
                .AsNoTracking()
                .Select(c => new
                {
                    c.SupportConversationId,
                    c.UserId,
                    c.CreatedAtUtc,
                    c.User.FullName,
                    c.User.Email,
                    Last = c.Messages
                        .OrderByDescending(m => m.SentAtUtc)
                        .Select(m => new { m.Text, m.SentAtUtc, m.SenderUserId })
                        .FirstOrDefault()
                })
                .ToListAsync(cancellationToken);

            var roles = await RolesOfAsync(conversations.Select(c => c.UserId).ToList(), cancellationToken);

            return conversations
                .Select(c => new SupportConversationSummaryDto
                {
                    SupportConversationId = c.SupportConversationId,
                    OwnerUserId = c.UserId,
                    OwnerName = c.FullName,
                    OwnerEmail = c.Email ?? string.Empty,
                    OwnerRole = roles.GetValueOrDefault(c.UserId, string.Empty),
                    LastMessagePreview = c.Last?.Text,
                    LastActivityUtc = c.Last?.SentAtUtc ?? c.CreatedAtUtc,
                    IsAwaitingReply = c.Last is not null && c.Last.SenderUserId == c.UserId
                })
                .OrderByDescending(x => x.LastActivityUtc)
                .ToList();
        }

        public async Task<SupportConversationDetailsDto?> GetConversationByIdForAdminAsync(
            Guid conversationId,
            int messageLimit = MessagePaging.PageSize,
            CancellationToken cancellationToken = default)
        {
            var details = await LoadDetailsAsync(conversationId, messageLimit, cancellationToken);
            if (details is null)
                return null;

            details.OwnerRole = (await RolesOfAsync(new List<string> { details.OwnerUserId }, cancellationToken))
                .GetValueOrDefault(details.OwnerUserId, string.Empty);
            return details;
        }

        // The conversation with its latest messageLimit messages only (+1 to know whether older ones exist)
        private async Task<SupportConversationDetailsDto?> LoadDetailsAsync(
            Guid conversationId, int messageLimit, CancellationToken cancellationToken)
        {
            messageLimit = MessagePaging.Normalize(messageLimit);

            var details = await _dbContext.SupportConversations
                .AsNoTracking()
                .Where(c => c.SupportConversationId == conversationId)
                .Select(c => new SupportConversationDetailsDto
                {
                    SupportConversationId = c.SupportConversationId,
                    OwnerUserId = c.UserId,
                    OwnerName = c.User.FullName,
                    OwnerEmail = c.User.Email ?? string.Empty,
                    CreatedAtUtc = c.CreatedAtUtc
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (details is null)
                return null;

            var ownerId = details.OwnerUserId;
            var latest = await _dbContext.SupportMessages
                .AsNoTracking()
                .Where(m => m.SupportConversationId == conversationId)
                .OrderByDescending(m => m.SentAtUtc)
                .Take(messageLimit + 1)
                .Select(m => new SupportMessageDto
                {
                    SupportMessageId = m.SupportMessageId,
                    SenderUserId = m.SenderUserId,
                    SenderName = m.SenderUser.FullName,
                    IsFromAdmin = m.SenderUserId != ownerId,
                    Text = m.Text,
                    SentAtUtc = m.SentAtUtc
                })
                .ToListAsync(cancellationToken);

            details.HasEarlierMessages = latest.Count > messageLimit;
            details.MessageLimit = messageLimit;
            details.Messages = latest.Take(messageLimit).OrderBy(m => m.SentAtUtc).ToList();
            return details;
        }

        // UserId -> role name (Patient / Doctor) from the Identity tables
        private async Task<Dictionary<string, string>> RolesOfAsync(List<string> userIds, CancellationToken cancellationToken)
        {
            var rows = await (
                from ur in _dbContext.UserRoles
                join r in _dbContext.Roles on ur.RoleId equals r.Id
                where userIds.Contains(ur.UserId)
                select new { ur.UserId, r.Name }).ToListAsync(cancellationToken);

            return rows
                .GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => g.First().Name ?? string.Empty);
        }

        public async Task<bool> CanAccessConversationAsync(
            Guid conversationId,
            string userId,
            bool isAdmin,
            CancellationToken cancellationToken = default)
        {
            if (isAdmin)
                return await _dbContext.SupportConversations
                    .AnyAsync(c => c.SupportConversationId == conversationId, cancellationToken);

            return await _dbContext.SupportConversations
                .AnyAsync(c => c.SupportConversationId == conversationId && c.UserId == userId, cancellationToken);
        }

        public async Task<int> CountAwaitingReplyAsync(CancellationToken cancellationToken = default)
        {
            // آخر رسالة في المحادثة مبعوتة من صاحبها نفسه = مستنية رد الأدمن
            return await _dbContext.SupportConversations
                .AsNoTracking()
                .Where(c => c.Messages.Any())
                .CountAsync(c => c.Messages
                    .OrderByDescending(m => m.SentAtUtc)
                    .Select(m => m.SenderUserId)
                    .FirstOrDefault() == c.UserId, cancellationToken);
        }

        public async Task<string?> SendMessageAsync(
            Guid conversationId,
            string senderUserId,
            bool isAdmin,
            string text,
            CancellationToken cancellationToken = default)
        {
            var trimmed = text?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
                return "Message text is required.";

            var conversation = await _dbContext.SupportConversations
                .FirstOrDefaultAsync(c => c.SupportConversationId == conversationId, cancellationToken);

            if (conversation is null)
                return "Support conversation not found.";

            // قاعدة الأمان: المرسل لازم يكون صاحب المحادثة أو أدمن فقط
            if (!isAdmin && conversation.UserId != senderUserId)
                return "You are not authorized to send messages in this support conversation.";

            var message = new SupportMessage
            {
                SupportConversationId = conversation.SupportConversationId,
                SenderUserId = senderUserId,
                Text = trimmed,
                SentAtUtc = DateTimeOffset.UtcNow
            };

            _dbContext.SupportMessages.Add(message);

            // لو المريض/الدكتور هو اللي كتب: إشعار SupportMessageFromUser لكل الأدمنز (قرار 2026-11-29)
            if (!isAdmin)
            {
                var senderName = await _dbContext.Users
                    .Where(u => u.Id == senderUserId)
                    .Select(u => u.FullName)
                    .FirstAsync(cancellationToken);

                await _notificationService.NotifyAdminsAsync(
                    NotificationEventType.SupportMessageFromUser,
                    "New support message",
                    $"{senderName}: {trimmed}",
                    saveChanges: false,
                    cancellationToken: cancellationToken);
            }

            // لو الأدمن هو اللي رد: نبعت إشعار SupportMessageReceived للمريض/الدكتور
            if (isAdmin)
            {
                await _notificationService.CreateAsync(new CreateNotificationDto
                {
                    UserId = conversation.UserId,
                    EventType = NotificationEventType.SupportMessageReceived,
                    Title = "New reply from Support",
                    Body = trimmed.Length > 120 ? trimmed[..120] + "..." : trimmed
                }, saveChanges: false, cancellationToken: cancellationToken);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return null;
        }
    }
}