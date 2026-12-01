namespace MVC.BLL.Interfaces
{
    // Module 6: delivers pending Email / SMS notifications after their transaction committed (max 3 attempts).
    // Called on a timer by MVC.PL/BackgroundServices/NotificationDeliveryWorker; the worker only schedules the runs.
    public interface INotificationDeliveryService
    {
        // Returns how many notifications were looked at in this run
        Task<int> DeliverPendingAsync(CancellationToken ct = default);
    }
}
