using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Booking;

public class ShiftSummaryDto
{
    public Guid ShiftId { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int MaxPatients { get; set; }
    public List<DayOfWeek> Days { get; set; } = new();
}

public class DoctorLocationDto
{
    public Guid DoctorLocationId { get; set; }
    public string Name { get; set; } = null!;
    public LocationType LocationType { get; set; }
    public string City { get; set; } = null!;
    public string Address { get; set; } = null!;
    public decimal VisitFee { get; set; }
    public List<ShiftSummaryDto> Shifts { get; set; } = new();
}