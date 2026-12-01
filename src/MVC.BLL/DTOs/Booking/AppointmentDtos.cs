namespace MVC.BLL.DTOs.Booking;

public class ConfirmResultDto
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public Guid? AppointmentId { get; set; }
}

public class AppointmentConfirmationDto
{
    public Guid AppointmentId { get; set; }
    public string DoctorName { get; set; } = null!;
    public string LocationName { get; set; } = null!;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public decimal VisitFee { get; set; }
    public int TurnNumber { get; set; }
}