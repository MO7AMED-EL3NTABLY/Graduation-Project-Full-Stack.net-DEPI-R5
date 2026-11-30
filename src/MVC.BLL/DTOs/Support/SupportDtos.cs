namespace MVC.BLL.DTOs.Support
{
    public class SupportMessageDto
    {
        public Guid SupportMessageId { get; set; }
        public string SenderUserId { get; set; } = null!;
        public string SenderName { get; set; } = null!;
        public bool IsFromAdmin { get; set; }
        public string Text { get; set; } = null!;
        public DateTimeOffset SentAtUtc { get; set; }
    }

    public class SupportConversationDetailsDto
    {
        public Guid SupportConversationId { get; set; }
        public string OwnerUserId { get; set; } = null!;
        public string OwnerName { get; set; } = null!;
        public string OwnerEmail { get; set; } = null!;
        public string OwnerRole { get; set; } = string.Empty; // Patient / Doctor (admin page: "Patient · email · since March 2026")
        public DateTimeOffset CreatedAtUtc { get; set; }
        public bool HasEarlierMessages { get; set; } // Older messages exist beyond MessageLimit
        public int MessageLimit { get; set; }
        public IReadOnlyList<SupportMessageDto> Messages { get; set; } = Array.Empty<SupportMessageDto>();
    }

    public class SupportConversationSummaryDto
    {
        public Guid SupportConversationId { get; set; }
        public string OwnerUserId { get; set; } = null!;
        public string OwnerName { get; set; } = null!;
        public string OwnerEmail { get; set; } = null!;
        public string OwnerRole { get; set; } = string.Empty; // Patient / Doctor (admin list badge + filter tabs)
        public string? LastMessagePreview { get; set; }
        public DateTimeOffset LastActivityUtc { get; set; }

        // آخر رسالة من صاحب المحادثة (مريض/دكتور) ولسه الأدمن مردش عليها
        public bool IsAwaitingReply { get; set; }
    }
}