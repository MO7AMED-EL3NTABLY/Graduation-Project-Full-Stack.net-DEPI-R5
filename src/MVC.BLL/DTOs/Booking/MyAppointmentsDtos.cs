using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Booking;

public class MyAppointmentDto
{
    public Guid AppointmentId { get; set; }
    public string DoctorId { get; set; } = null!;
    public string DoctorName { get; set; } = null!;
    public string SpecialtyName { get; set; } = null!;
    public string LocationName { get; set; } = null!;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int TurnNumber { get; set; }
    public AppointmentStatus Status { get; set; }
    public bool CanCancel { get; set; }
}

public class CancelResultDto
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}