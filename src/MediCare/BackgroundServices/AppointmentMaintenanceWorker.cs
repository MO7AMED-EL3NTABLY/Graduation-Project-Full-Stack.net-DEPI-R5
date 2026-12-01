using MVC.BLL.Interfaces;

namespace MVC.PL.BackgroundServices;

public class AppointmentMaintenanceWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AppointmentMaintenanceWorker> _logger;

    public AppointmentMaintenanceWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<AppointmentMaintenanceWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IAppointmentMaintenanceService>();

                var (missed, holds) = await service.RunAsync();

                if (missed > 0 || holds > 0)
                    _logger.LogInformation("Maintenance: {Missed} appointments marked Missed, {Holds} expired holds removed.", missed, holds);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Appointment maintenance failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}