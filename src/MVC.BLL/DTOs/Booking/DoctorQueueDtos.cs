using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Booking;

public class QueueItemDto
{
    public Guid AppointmentId { get; set; }
    public string PatientName { get; set; } = null!;
    public int TurnNumber { get; set; }   // 0 for cancelled
    public AppointmentStatus Status { get; set; }
}

public class QueueShiftDto
{
    public Guid ShiftId { get; set; }          // AdditionalShiftId when IsAdditional
    public bool IsAdditional { get; set; }
    public string LocationName { get; set; } = null!;
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int MaxPatients { get; set; }
    public List<QueueItemDto> Patients { get; set; } = new();
}

public class DoctorQueueDto
{
    public DateOnly Date { get; set; }
    public List<QueueShiftDto> Shifts { get; set; } = new();

    public int BookedToday => Shifts.Sum(s => s.Patients.Count(p => p.Status != AppointmentStatus.Cancelled));
    public int CancelledToday => Shifts.Sum(s => s.Patients.Count(p => p.Status == AppointmentStatus.Cancelled));
    public int MissedToday => Shifts.Sum(s => s.Patients.Count(p => p.Status == AppointmentStatus.Missed));
}