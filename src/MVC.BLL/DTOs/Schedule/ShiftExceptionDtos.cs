using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Schedule
{
    // One exception in the doctor's list
    public class ShiftExceptionListItemDto
    {
        public Guid ShiftExceptionId { get; set; }
        public string ClinicName { get; set; } = null!;
        public DateOnly ExceptionDate { get; set; }
        public ShiftExceptionType ExceptionType { get; set; }
        public TimeOnly ShiftStartTime { get; set; } // the usual hours
        public TimeOnly ShiftEndTime { get; set; }
        public TimeOnly? StartTime { get; set; } // the special hours, empty when blocked
        public TimeOnly? EndTime { get; set; }
        public string? Reason { get; set; }
    }

    // Data coming from the add form
    public class ShiftExceptionInputDto
    {
        public Guid ShiftId { get; set; }
        public DateOnly ExceptionDate { get; set; }
        public ShiftExceptionType ExceptionType { get; set; }
        public TimeOnly? StartTime { get; set; }
        public TimeOnly? EndTime { get; set; }
        public string? Reason { get; set; }
    }
}