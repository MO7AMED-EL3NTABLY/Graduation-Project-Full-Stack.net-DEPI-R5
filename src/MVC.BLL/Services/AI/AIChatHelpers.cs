using MVC.BLL.AI;
using MVC.BLL.DTOs.AI;
using System.Text.Json;

namespace MVC.BLL.Services.AI
{
    // Shared helpers for the AI chats (history from the browser + the model's JSON reply)
    internal static class AIChatHelpers
    {
        // The history comes from the browser, so it is never trusted:
        // only user/assistant roles, no empty messages, the last N messages, and each one cut to a max length
        public static List<GroqMessageDto> CleanHistory(IEnumerable<AIChatTurnDto>? history)
        {
            if (history is null)
                return new List<GroqMessageDto>();

            return history
                .Where(t => t is not null
                            && (t.Role == "user" || t.Role == "assistant")
                            && !string.IsNullOrWhiteSpace(t.Content))
                .TakeLast(AILimits.MaxHistoryMessages)
                .Select(t => new GroqMessageDto
                {
                    Role = t.Role,
                    Content = Cut(t.Content.Trim(), AILimits.MaxHistoryMessageLength)
                })
                .ToList();
        }

        public static string Cut(string text, int max) =>
            text.Length <= max ? text : text[..max];

        public static string LanguageName(string uiLanguage) =>
            uiLanguage == "ar" ? "Arabic" : "English";

        // Reads the JSON object the model returned (also when it is wrapped in ```json fences)
        public static JsonElement ParseObject(string raw)
        {
            var start = raw.IndexOf('{');
            var end = raw.LastIndexOf('}');
            if (start < 0 || end <= start)
                throw new JsonException("The AI reply is not a JSON object.");

            using var doc = JsonDocument.Parse(raw[start..(end + 1)]);
            return doc.RootElement.Clone();
        }

        public static string GetString(JsonElement obj, string name)
        {
            foreach (var p in obj.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                    return p.Value.GetString()?.Trim() ?? string.Empty;
            return string.Empty;
        }

        public static List<string> GetStringList(JsonElement obj, string name)
        {
            foreach (var p in obj.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array)
                    return p.Value.EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String)
                        .Select(e => e.GetString()!.Trim())
                        .Where(s => s.Length > 0)
                        .ToList();
            return new List<string>();
        }
    }
}
