using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Booking;

public class AdminAppointmentFilterDto
{
    public string? Search { get; set; }          // patient or doctor name
    public AppointmentStatus? Status { get; set; }
    public DateOnly? Date { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 15;
}

public class AdminAppointmentItemDto
{
    public Guid AppointmentId { get; set; }
    public string PatientName { get; set; } = null!;
    public string DoctorName { get; set; } = null!;
    public string LocationName { get; set; } = null!;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int TurnNumber { get; set; }          // 0 for cancelled
    public decimal VisitFee { get; set; }
    public AppointmentStatus Status { get; set; }
    public string? CancellationReason { get; set; }
}

public class AdminAppointmentsResultDto
{
    public PagedResult<AdminAppointmentItemDto> Items { get; set; } = null!;
    public int Confirmed { get; set; }
    public int Completed { get; set; }
    public int Cancelled { get; set; }
    public int Missed { get; set; }
}