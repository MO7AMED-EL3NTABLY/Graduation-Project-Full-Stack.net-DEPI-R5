using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MVC.BLL.Common;

namespace MVC.BLL.DTOs.Chat
{
    public class ChatThreadSummaryDto
    {
        public Guid ChatThreadId { get; set; }
        public string OtherPartyName { get; set; } = null!;
        public bool OtherPartyIsActive { get; set; }
        public string OtherPartyUserId { get; set; } = null!;
        public bool OtherPartyIsDoctor { get; set; } // A doctor's photo is public; a patient's is not (FilesController)
        public bool OtherPartyHasPhoto { get; set; }
        public string? LastMessagePreview { get; set; }
        public DateTimeOffset? LastMessageAtUtc { get; set; }
        public int UnreadCount { get; set; }
    }

    public class ChatMessageDto
    {
        public Guid ChatMessageId { get; set; }
        public Guid ChatThreadId { get; set; }
        public string SenderUserId { get; set; } = null!;
        public string SenderName { get; set; } = null!;
        public bool IsMine { get; set; }
        public string? Text { get; set; }
        public bool HasAttachment { get; set; }
        public string? OriginalFileName { get; set; }
        public bool IsRead { get; set; }
        public DateTimeOffset SentAtUtc { get; set; }
        public long? FileSizeBytes { get; set; } // Shown next to the attachment name (Figma S01)
    }

    public class ChatThreadDetailsDto
    {
        public Guid ChatThreadId { get; set; }
        public bool HasEarlierMessages { get; set; } // Older messages exist beyond MessageLimit
        public int MessageLimit { get; set; }
        public string OtherPartyUserId { get; set; } = null!;
        public string OtherPartyName { get; set; } = null!;
        public bool OtherPartyHasPhoto { get; set; }
        // The doctor's specialty under the name (only when the other party is the doctor)
        public string? OtherPartySpecialtyEn { get; set; }
        public string? OtherPartySpecialtyAr { get; set; }
        public DateTimeOffset CreatedAtUtc { get; set; } // The chat started after the first completed visit
        // For the doctor: "Patient · 34 years · Male" under the name
        public int? PatientAge { get; set; }
        public MVC.DAL.Enums.Gender? PatientGender { get; set; }
        public bool CanSend { get; set; }
        public IReadOnlyList<ChatMessageDto> Messages { get; set; } = Array.Empty<ChatMessageDto>();
    }

    public class SendChatMessageDto
    {
        public Guid ChatThreadId { get; set; }
        public string? Text { get; set; }
        public FileUpload? Attachment { get; set; }
    }
}