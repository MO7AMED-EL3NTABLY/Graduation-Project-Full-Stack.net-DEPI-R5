using Microsoft.Extensions.Options;
using MVC.BLL.AI;
using MVC.BLL.DTOs.AI;
using MVC.BLL.Interfaces;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Linq;

namespace MVC.BLL.Services.AI
{
    public class GroqAIService : IGroqAIService
    {
        private readonly HttpClient _httpClient;
        private readonly GroqOptions _options;

        public GroqAIService(
            HttpClient httpClient,
            IOptions<GroqOptions> options)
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


            if (messages.Any(m =>
                m == null ||
                string.IsNullOrWhiteSpace(m.Content) ||
                !new[] { "system", "user", "assistant" }.Contains(m.Role)))
            {
                throw new ArgumentException(
                    "Messages contain invalid data.",
                    nameof(messages));
            }

            var requestBody = new
            {
                model = _options.Model,
                messages = messages.Select(m => new
                {
                    role = m.Role,
                    content = m.Content
                }),
                include_reasoning = false
            };

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                "https://api.groq.com/openai/v1/chat/completions");

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", _options.ApiKey);

            request.Content = JsonContent.Create(requestBody);

            using var response = await _httpClient.SendAsync(
                request,
                cancellationToken);

            var responseContent =
                await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"Groq API request failed. Status: {(int)response.StatusCode}",
                    null,
                    response.StatusCode);
            }

            using var json = JsonDocument.Parse(responseContent);

            if (!json.RootElement.TryGetProperty("choices", out var choices) ||
                choices.GetArrayLength() == 0 ||
                !choices[0].TryGetProperty("message", out var message) ||
                !message.TryGetProperty("content", out var content))
            {
                throw new InvalidOperationException(
                    "Groq returned an invalid response.");
            }

            return content.GetString()
                ?? throw new InvalidOperationException("Groq returned empty content.");


        }
    }
}
