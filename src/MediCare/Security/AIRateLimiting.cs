using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using System.Security.Claims;
using System.Threading.RateLimiting;

namespace MVC.PL.Security
{
    // Module 8 - AI requests are limited per user with ASP.NET Core rate limiting, no table (Design Doc §4.4, §11.1)
    //   Ask AI on Medicine + report explanation: 20 requests per hour
    //   Emergency Assistant: its own 30 requests per hour, so the other AI features never block it
    public static class AIRateLimiting
    {
        public const string AssistantPolicy = "ai-assistant";
        public const string EmergencyPolicy = "ai-emergency";

        public const int AssistantPerHour = 20;
        public const int EmergencyPerHour = 30;

        public const string LimitReachedMessage = "You have reached the AI request limit for this hour. Please try again later.";

        public static IServiceCollection AddAIRateLimiting(this IServiceCollection services)
        {
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                options.AddPolicy(AssistantPolicy, context => PerUser(context, AssistantPerHour));
                options.AddPolicy(EmergencyPolicy, context => PerUser(context, EmergencyPerHour));

                // The AI pages call the endpoints with fetch, so the answer is JSON with a translated message
                options.OnRejected = async (context, cancellationToken) =>
                {
                    var localizer = context.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();
                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    await context.HttpContext.Response.WriteAsJsonAsync(
                        new { error = localizer[LimitReachedMessage].Value },
                        cancellationToken);
                };
            });

            return services;
        }

        // One sliding window of 1 hour per signed-in user (the endpoints require a Patient account)
        private static RateLimitPartition<string> PerUser(HttpContext context, int perHour)
        {
            var key = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? context.Connection.RemoteIpAddress?.ToString()
                      ?? "anonymous";

            return RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = perHour,
                Window = TimeSpan.FromHours(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0,
                AutoReplenishment = true
            });
        }
    }
}
