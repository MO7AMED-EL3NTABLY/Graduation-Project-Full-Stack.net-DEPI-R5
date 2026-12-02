using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MVC.BLL.AI;
using MVC.BLL.Common;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using System.Text.Json;

namespace MVC.BLL.Services.AI
{
    // Module 8 - Emergency Assistant (Design Doc §11.4). Its own temporary chat, separate from the AI assistant.
    // The first sentence "اتصل بالإسعاف 123." is added by the code so it is always exactly right
    public class EmergencyAIService : IEmergencyAIService
    {
        private readonly MediCareDbContext _db;
        private readonly IGroqAIService _groq;
        private readonly ILogger<EmergencyAIService> _logger;

        public EmergencyAIService(MediCareDbContext db, IGroqAIService groq, ILogger<EmergencyAIService> logger)
        {
            _db = db;
            _groq = groq;
            _logger = logger;
        }

        public async Task<ServiceResult<EmergencyReplyDto>> SendAsync(
            string patientId,
            EmergencyChatRequestDto request,
            string uiLanguage,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var message = request.Message?.Trim() ?? string.Empty;
            if (message.Length == 0)
                return ServiceResult<EmergencyReplyDto>.Fail(AIAssistantService.ErrEmptyMessage);
            if (message.Length > AILimits.MaxMessageLength)
                return ServiceResult<EmergencyReplyDto>.Fail(AIAssistantService.ErrTooLong);

            // The patient's own recorded chronic conditions - used to avoid unsuitable advice
            var conditions = await _db.PatientConditions
                .AsNoTracking()
                .Where(c => c.PatientId == patientId)
                .Select(c => c.Name)
                .Distinct()
                .ToListAsync(cancellationToken);

            var messages = new List<GroqMessageDto>
            {
                new() { Role = "system", Content = BuildSystemPrompt(uiLanguage, conditions) }
            };
            messages.AddRange(AIChatHelpers.CleanHistory(request.History));
            messages.Add(new GroqMessageDto { Role = "user", Content = message });

            try
            {
                var raw = await _groq.GetChatCompletionAsync(messages, cancellationToken);
                var json = AIChatHelpers.ParseObject(raw);

                var steps = AIChatHelpers.GetStringList(json, "steps");
                if (steps.Count == 0)
                    return ServiceResult<EmergencyReplyDto>.Fail(AIAssistantService.ErrUnavailable);

                return ServiceResult<EmergencyReplyDto>.Success(new EmergencyReplyDto
                {
                    FirstSentence = AILimits.EmergencyFirstSentence,
                    Steps = steps,
                    DangerSigns = AIChatHelpers.GetStringList(json, "dangerSigns"),
                    ConditionsConsidered = conditions
                });
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                _logger.LogWarning("Emergency assistant request failed: {ErrorType}", ex.GetType().Name);
                return ServiceResult<EmergencyReplyDto>.Fail(AIAssistantService.ErrUnavailable);
            }
        }

        private static string BuildSystemPrompt(string uiLanguage, List<string> conditions)
        {
            var conditionsText = conditions.Count == 0
                ? "None recorded."
                : string.Join(", ", conditions);

            return $$"""
                You are the MediCare Emergency Assistant. The patient describes an emergency
                (for themselves or someone near them). The app ALWAYS shows "اتصل بالإسعاف 123."
                (call the ambulance on 123) before your answer, so do not repeat it.

                YOUR ANSWER:
                - "steps": clear, numbered-in-order, immediate first-aid steps and practical safety
                  measures for the described emergency, to do while waiting for the ambulance.
                  Short sentences. 3 to 7 steps.
                - "dangerSigns": the danger signs that need immediate hospital or emergency care
                  for this situation. 2 to 5 short items.

                SAFETY RULES:
                - Never prescribe injections or prescription-only medicines.
                - You may mention only an over-the-counter pain or fever reducer, without any dose;
                  tell the user to follow the package leaflet or ask a pharmacist.
                - The app has no allergy records. Never claim you checked allergies. When you mention
                  an over-the-counter medicine, remind the user to consider their known allergies.
                - Never diagnose. Never tell the user that emergency help is not needed.
                - The patient's recorded chronic conditions: {{conditionsText}}
                  Use them to avoid advice that may be unsuitable for them.
                - If the message is not about an emergency or first aid, put one step asking the
                  user to describe the emergency, and leave "dangerSigns" empty.

                STYLE:
                - Reply in the same language as the patient's latest message.
                  If that is unclear, reply in {{AIChatHelpers.LanguageName(uiLanguage)}}.
                - Do not add a disclaimer; the app adds its own fixed disclaimer.

                OUTPUT:
                Return ONLY a valid JSON object with exactly these properties:
                {"steps": ["..."], "dangerSigns": ["..."]}
                Plain text items, no numbering inside the items, no Markdown.
                """;
        }
    }
}
