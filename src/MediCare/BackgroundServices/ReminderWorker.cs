using MVC.BLL.Interfaces;

namespace MVC.PL.BackgroundServices
{
    // Runs every minute and asks the BLL to send the due reminders (appointment + medication).
    // The worker only schedules the runs; the rules live in MVC.BLL/Services/ReminderProcessingService.
    public class ReminderWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ReminderWorker> _logger;

        public ReminderWorker(IServiceScopeFactory scopeFactory, ILogger<ReminderWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Interval);

            while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope(); // A new DbContext for each run
                    await scope.ServiceProvider.GetRequiredService<IReminderProcessingService>()
                        .ProcessDueRemindersAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Error while processing due reminders.");
                }
            }
        }
    }
}
