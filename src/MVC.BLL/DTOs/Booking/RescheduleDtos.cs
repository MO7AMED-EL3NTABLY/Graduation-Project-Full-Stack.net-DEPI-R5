namespace MVC.BLL.DTOs.Booking;

public class RescheduleContextDto
{
    public Guid AppointmentId { get; set; }
    public string DoctorId { get; set; } = null!;
    public Guid DoctorLocationId { get; set; }
    public Guid ShiftId { get; set; }          // AdditionalShiftId when IsAdditional
    public bool IsAdditional { get; set; }
    public string LocationName { get; set; } = null!;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool CanReschedule { get; set; }
}

public class RescheduleSummaryDto
{
    public Guid HoldId { get; set; }
    public Guid OriginalAppointmentId { get; set; }
    public string DoctorId { get; set; } = null!;
    public string DoctorName { get; set; } = null!;
    public Guid DoctorLocationId { get; set; }

    public string OldLocationName { get; set; } = null!;
    public DateOnly OldDate { get; set; }
    public TimeOnly OldStartTime { get; set; }
    public TimeOnly OldEndTime { get; set; }

    public string NewLocationName { get; set; } = null!;
    public DateOnly NewDate { get; set; }
    public TimeOnly NewStartTime { get; set; }
    public TimeOnly NewEndTime { get; set; }

    public decimal VisitFee { get; set; }
    public int TurnNumber { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}