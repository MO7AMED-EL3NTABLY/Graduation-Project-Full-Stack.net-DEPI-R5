using MVC.BLL.Interfaces;

namespace MVC.PL.BackgroundServices
{
    // Runs the Module 4 background rules every 15 minutes (and once at startup)
    public class PrescriptionLifecycleWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<PrescriptionLifecycleWorker> _logger;

        public PrescriptionLifecycleWorker(IServiceScopeFactory scopes, ILogger<PrescriptionLifecycleWorker> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    using var scope = _scopes.CreateScope(); // A new DbContext for each run
                    await scope.ServiceProvider.GetRequiredService<IPrescriptionLifecycleService>().RunAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Prescription lifecycle run failed."); // Try again next time
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
