namespace MVC.BLL.Interfaces
{
    // Module 6: sends the reminders that are due (appointment 24h reminders and medication reminders).
    // Called on a timer by MVC.PL/BackgroundServices/ReminderWorker; the worker only schedules the runs.
    public interface IReminderProcessingService
    {
        // Returns how many due reminders were handled (sent or cancelled)
        Task<int> ProcessDueRemindersAsync(CancellationToken ct = default);
    }
}
