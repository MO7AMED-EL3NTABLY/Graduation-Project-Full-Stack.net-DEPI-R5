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
        public IReadOnlyList<SupportMessageDto> Messages { get; set; } = Array.Empty<SupportMessageDto>();
    }

    public class SupportConversationSummaryDto
    {
        public Guid SupportConversationId { get; set; }
        public string OwnerUserId { get; set; } = null!;
        public string OwnerName { get; set; } = null!;
        public string OwnerEmail { get; set; } = null!;
        public string? LastMessagePreview { get; set; }
        public DateTimeOffset LastActivityUtc { get; set; }
    }
}