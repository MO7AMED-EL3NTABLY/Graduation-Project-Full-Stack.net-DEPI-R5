using Microsoft.Extensions.Options;
using MVC.BLL.AI;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MVC.BLL.Services.AI
{
    // The only class that talks to the LLM provider (Groq), so the provider can be replaced (Design Doc §4.2)
    public class GroqAIService : IGroqAIService
    {
        private const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";
        private static readonly string[] AllowedRoles = { "system", "user", "assistant" };

        private readonly HttpClient _httpClient;
        private readonly GroqOptions _options;

        public GroqAIService(HttpClient httpClient, IOptions<GroqOptions> options)
        {
            _httpClient = httpClient;
            _options = options.Value;
        }

        public async Task<string> GetChatCompletionAsync(
            List<GroqMessageDto> messages,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(messages);

            if (messages.Count == 0)
                throw new ArgumentException("Messages cannot be empty.", nameof(messages));

            if (messages.Any(m => m is null
                                  || string.IsNullOrWhiteSpace(m.Content)
                                  || !AllowedRoles.Contains(m.Role)))
                throw new ArgumentException("Messages contain invalid data.", nameof(messages));

            var requestBody = new
            {
                model = _options.Model,
                messages = messages.Select(m => new { role = m.Role, content = m.Content }),
                response_format = new { type = "json_object" }, // The reply must be a JSON object
                include_reasoning = false
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
            request.Content = JsonContent.Create(requestBody);

            using var response = await _httpClient.SendAsync(request, cancellationToken);

            // The provider's error body is not returned or logged - it may echo the patient's text
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"Groq API request failed. Status: {(int)response.StatusCode}",
                    null,
                    response.StatusCode);

            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            using var json = JsonDocument.Parse(responseContent);

            if (!json.RootElement.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array
                || choices.GetArrayLength() == 0
                || !choices[0].TryGetProperty("message", out var message)
                || !message.TryGetProperty("content", out var content)
                || content.ValueKind != JsonValueKind.String)
                throw new InvalidOperationException("Groq returned an invalid response.");

            var text = content.GetString();
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("Groq returned empty content.");

            return text;
        }
    }
}
