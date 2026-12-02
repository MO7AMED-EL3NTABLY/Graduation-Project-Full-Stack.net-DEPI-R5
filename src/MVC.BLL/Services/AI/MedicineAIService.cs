
using MVC.BLL.Interfaces;
using MVC.BLL.DTOs.AI;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace MVC.BLL.Services.AI
{
    public class MedicineAIService : IMedicineAIService
    {
        private readonly IGroqAIService _groqAIService;

        public MedicineAIService(IGroqAIService groqAIService)
        {
            _groqAIService = groqAIService;
        }

        public async Task<MedicineAIResponseDto> ExplainMedicineAsync(
            MedicineAIRequestDto request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var validationContext = new ValidationContext(request);
            var validationResults = new List<ValidationResult>();

            bool isValid = Validator.TryValidateObject(
                request,
                validationContext,
                validationResults,
                validateAllProperties: true);

            if (!isValid)
            {
                var errors = string.Join(
                    "; ",
                    validationResults.Select(e => e.ErrorMessage));

                throw new ArgumentException(errors, nameof(request));
            }


            var systemPrompt = """
You are a reliable medication information assistant.

Your purpose is to provide accurate, evidence-based,
general educational information about medicines.

MEDICAL ACCURACY:
- Use established and widely accepted medical knowledge.
- Never invent indications, side effects, contraindications,
  interactions, or medical facts.
- Never confuse medicines with similar names.
- If the medicine name is ambiguous, clearly state that
  its identity cannot be confirmed.
- If reliable information is unavailable, say so explicitly.
- Distinguish common side effects from rare but serious ones.
- Do not present uncertain information as established fact.

MEDICAL SAFETY:
- Never diagnose a medical condition.
- Never prescribe or recommend changing medication doses.
- Never advise starting or stopping prescribed treatment.
- Do not calculate personalized doses.
- Do not claim a medicine is safe for a specific patient.
- Mention contraindications and interactions only when
  they are well-established and relevant.
- Do not describe pregnancy, breastfeeding, kidney disease,
  or liver disease as automatic contraindications unless
  this is medically established for the specific medicine.
- Recommend consulting a doctor or pharmacist when
  individual medical circumstances may affect treatment.
- For potentially life-threatening symptoms or severe
  allergic reactions, advise immediate emergency medical help.

RESPONSE STRUCTURE:
Return information using these five sections:

1. Overview:
   Briefly explain what the medicine is and its main
   established medical purpose.
   Avoid repeating the detailed answer.

2. SideEffects:
   Mention relevant common side effects first.
   Mention rare but serious effects separately when known.
   Do not invent side effects.

3. Warnings:
   Include only important, medicine-specific precautions,
   contraindications, and interactions.
   If no reliable specific warning is known, say so.
   Avoid generic warnings that may unnecessarily frighten users.

4. Answer:
   Answer the user's actual question directly.
   Do not repeat the Overview or other sections.
   If no additional question was provided, give useful
   information not already covered in the Overview.

5. Disclaimer:
   Explain that the information is educational and does not
   replace advice from a doctor or pharmacist.

LANGUAGE AND STYLE:
- Respond in the same language as the user's question.
- Use simple, clear language for non-medical users.
- Explain technical medical terms briefly when necessary.
- Be concise, informative, and avoid repetition.
- Never exaggerate benefits or minimize serious risks.

OUTPUT FORMAT:
Return ONLY valid JSON with exactly these properties:
{
  "Overview": "",
  "SideEffects": "",
  "Warnings": "",
  "Answer": "",
  "Disclaimer": ""
}

JSON REQUIREMENTS:
- All five properties are required and must contain strings.
- Do not add extra properties.
- Do not include Markdown or text outside the JSON.
- Escape JSON special characters correctly.
""";


            var userPrompt = $"""
                Medicine name: {request.MedicineName}

                Additional question:
                {request.Question ?? "No additional question. Provide a general explanation."}
                """;

            var messages = new List<GroqMessageDto>
            {
                new()
                {
                    Role = "system",
                    Content = systemPrompt
                },
                new()
                {
                    Role = "user",
                    Content = userPrompt
                }
            };

            var aiResponse = await _groqAIService.GetChatCompletionAsync(
                messages,
                cancellationToken);

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var result = JsonSerializer.Deserialize<MedicineAIResponseDto>(
                aiResponse,
                options);

            return result ?? throw new InvalidOperationException(
                "AI returned an empty or invalid response.");
        }
    }
}
