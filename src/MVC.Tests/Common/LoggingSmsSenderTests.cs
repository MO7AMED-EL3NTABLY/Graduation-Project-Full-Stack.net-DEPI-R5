using Microsoft.Extensions.Logging;
using MVC.BLL.Services.Infrastructure;

namespace MVC.Tests.Common
{
    // The fake SMS sender may write the code only in Development
    public class LoggingSmsSenderTests
    {
        private sealed class ListLogger<T> : ILogger<T>
        {
            public List<string> Lines { get; } = new();
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => Lines.Add(formatter(state, exception));
        }

        private const string Phone = "+201012345678";
        private const string Message = "Your MediCare code is 482913";

        [Fact]
        public async Task Development_logs_the_message_to_test_the_flows()
        {
            var log = new ListLogger<LoggingSmsSender>();
            await new LoggingSmsSender(log, logMessageText: true).SendAsync(Phone, Message);

            Assert.Contains("482913", Assert.Single(log.Lines));
        }

        [Fact]
        public async Task Outside_development_the_code_and_full_number_are_never_logged()
        {
            var log = new ListLogger<LoggingSmsSender>();
            await new LoggingSmsSender(log, logMessageText: false).SendAsync(Phone, Message);

            var line = Assert.Single(log.Lines);
            Assert.DoesNotContain("482913", line);
            Assert.DoesNotContain(Phone, line);
            Assert.Contains("+20 101 •••• 678", line);
        }
    }
}
