using MVC.BLL.Interfaces;

namespace MVC.PL.BackgroundServices
{
    // Runs every 30 seconds and asks the BLL to deliver pending Email / SMS notifications (max 3 attempts).
    // The worker only schedules the runs; the rules live in MVC.BLL/Services/NotificationDeliveryService.
    public class NotificationDeliveryWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<NotificationDeliveryWorker> _logger;

        public NotificationDeliveryWorker(IServiceScopeFactory scopeFactory, ILogger<NotificationDeliveryWorker> logger)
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
                    await scope.ServiceProvider.GetRequiredService<INotificationDeliveryService>()
                        .DeliverPendingAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Error while delivering pending email/SMS notifications.");
                }
            }
        }
    }
}
