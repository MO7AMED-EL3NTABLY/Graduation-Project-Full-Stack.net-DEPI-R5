namespace MVC.BLL.DTOs.Booking;

public class HoldResultDto
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public Guid? HoldId { get; set; }
}

public class BookingSummaryDto
{
    public Guid HoldId { get; set; }
    public string DoctorId { get; set; } = null!;
    public string DoctorName { get; set; } = null!;
    public Guid DoctorLocationId { get; set; }
    public string LocationName { get; set; } = null!;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public decimal VisitFee { get; set; }
    public int TurnNumber { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}