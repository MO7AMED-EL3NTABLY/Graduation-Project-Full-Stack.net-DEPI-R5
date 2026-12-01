namespace MVC.BLL.DTOs.Schedule
{
    // One vacation in the doctor's list
    public class VacationListItemDto
    {
        public Guid VacationDayId { get; set; }
        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; } // the last vacation day
    }

    // Data coming from the add form
    public class VacationInputDto
    {
        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }
        public string? Reason { get; set; } // optional; stored on the cancelled appointments (empty -> NULL)
    }
}