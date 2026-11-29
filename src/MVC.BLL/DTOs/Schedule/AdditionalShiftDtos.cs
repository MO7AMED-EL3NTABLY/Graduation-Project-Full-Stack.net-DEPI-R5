namespace MVC.BLL.DTOs.Schedule
{
    // One extra shift in the doctor's list
    public class AdditionalShiftListItemDto
    {
        public Guid AdditionalShiftId { get; set; }
        public Guid DoctorLocationId { get; set; }
        public string ClinicName { get; set; } = null!;
        public DateOnly ShiftDate { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public int MaxPatients { get; set; }
        public bool IsActive { get; set; }
    }

    // Data coming from the add / edit form
    public class AdditionalShiftInputDto
    {
        public Guid DoctorLocationId { get; set; }
        public DateOnly ShiftDate { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public int MaxPatients { get; set; }
    }
}