using Microsoft.EntityFrameworkCore;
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
            CancellationToken cancellationToken = default)
        {
            var conversation = await _dbContext.SupportConversations
                .Include(c => c.User)
                .Include(c => c.Messages).ThenInclude(m => m.SenderUser)
                .FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);

            if (conversation is null)
            {
                conversation = new SupportConversation
                {
                    UserId = userId,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };

                _dbContext.SupportConversations.Add(conversation);
                await _dbContext.SaveChangesAsync(cancellationToken);

                conversation = await _dbContext.SupportConversations
                    .AsNoTracking()
                    .Include(c => c.User)
                    .Include(c => c.Messages).ThenInclude(m => m.SenderUser)
                    .FirstAsync(c => c.SupportConversationId == conversation.SupportConversationId, cancellationToken);
            }

            return MapToDetails(conversation);
        }

        public async Task<IReadOnlyList<SupportConversationSummaryDto>> GetAllConversationsForAdminAsync(
            CancellationToken cancellationToken = default)
        {
            var conversations = await _dbContext.SupportConversations
                .AsNoTracking()
                .Include(c => c.User)
                .Include(c => c.Messages)
                .ToListAsync(cancellationToken);

            return conversations
                .Select(c =>
                {
                    var lastMsg = c.Messages.OrderByDescending(m => m.SentAtUtc).FirstOrDefault();
                    return new SupportConversationSummaryDto
                    {
                        SupportConversationId = c.SupportConversationId,
                        OwnerUserId = c.UserId,
                        OwnerName = c.User.FullName,
                        OwnerEmail = c.User.Email ?? string.Empty,
                        LastMessagePreview = lastMsg?.Text,
                        LastActivityUtc = lastMsg?.SentAtUtc ?? c.CreatedAtUtc
                    };
                })
                .OrderByDescending(x => x.LastActivityUtc)
                .ToList();
        }

        public async Task<SupportConversationDetailsDto?> GetConversationByIdForAdminAsync(
            Guid conversationId,
            CancellationToken cancellationToken = default)
        {
            var conversation = await _dbContext.SupportConversations
                .AsNoTracking()
                .Include(c => c.User)
                .Include(c => c.Messages).ThenInclude(m => m.SenderUser)
                .FirstOrDefaultAsync(c => c.SupportConversationId == conversationId, cancellationToken);

            return conversation is null ? null : MapToDetails(conversation);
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

            // لو الأدمن هو اللي رد: نبعت إشعار SupportMessageReceived للمريض/الدكتور (الأدمن مبيستلمش إشعارات)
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

        private static SupportConversationDetailsDto MapToDetails(SupportConversation c)
        {
            return new SupportConversationDetailsDto
            {
                SupportConversationId = c.SupportConversationId,
                OwnerUserId = c.UserId,
                OwnerName = c.User.FullName,
                OwnerEmail = c.User.Email ?? string.Empty,
                Messages = c.Messages
                    .OrderBy(m => m.SentAtUtc)
                    .Select(m => new SupportMessageDto
                    {
                        SupportMessageId = m.SupportMessageId,
                        SenderUserId = m.SenderUserId,
                        SenderName = m.SenderUser.FullName,
                        IsFromAdmin = m.SenderUserId != c.UserId,
                        Text = m.Text,
                        SentAtUtc = m.SentAtUtc
                    })
                    .ToList()
            };
        }
    }
}