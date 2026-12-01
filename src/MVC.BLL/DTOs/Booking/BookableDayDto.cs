namespace MVC.BLL.DTOs.Booking;

public class BookableShiftDto
{
    public Guid ShiftId { get; set; }          // AdditionalShiftId when IsAdditional
    public bool IsAdditional { get; set; }     // a one-off extra shift (AdditionalShifts)
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int MaxPatients { get; set; }
    public int Booked { get; set; }
    public int Left => Math.Max(0, MaxPatients - Booked);
    public bool IsFull => Left == 0;
}

public class BookableDayDto
{
    public DateOnly Date { get; set; }
    public List<BookableShiftDto> Shifts { get; set; } = new();
    public bool IsOff => Shifts.Count == 0;
    public int Left => Shifts.Sum(s => s.Left);
}