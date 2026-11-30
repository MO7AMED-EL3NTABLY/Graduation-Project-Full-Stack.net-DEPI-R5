namespace MVC.BLL.DTOs.Schedule
{
    // One weekly shift in the doctor's list
    public class ShiftListItemDto
    {
        public Guid ShiftId { get; set; }
        public Guid DoctorLocationId { get; set; }
        public string ClinicName { get; set; } = null!;
        public List<DayOfWeek> Days { get; set; } = new();
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public int MaxPatients { get; set; }
        public bool IsActive { get; set; }
    }

    // Data coming from the add / edit form
    public class ShiftInputDto
    {
        public Guid DoctorLocationId { get; set; }
        public List<DayOfWeek> Days { get; set; } = new();
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public int MaxPatients { get; set; }
    }
}