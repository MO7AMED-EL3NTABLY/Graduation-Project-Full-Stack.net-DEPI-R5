using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Schedule
{
    // Figma D06 "This week": the doctor's 7 days (Saturday to Friday) with every shift occurrence

    // One occurrence on one day: a weekly shift (with its exception applied) or an extra shift
    public class WeekOccurrenceDto
    {
        public Guid? ShiftId { get; set; }            // weekly shift
        public Guid? AdditionalShiftId { get; set; }  // extra shift
        public string ClinicName { get; set; } = null!;
        public LocationType LocationType { get; set; }
        public TimeOnly StartTime { get; set; }        // effective times (special working hours applied)
        public TimeOnly EndTime { get; set; }
        public int MaxPatients { get; set; }
        public int Booked { get; set; }                // Confirmed + Completed + Missed appointments
        public bool IsBlocked { get; set; }            // a Blocked exception on this date
        public bool IsSpecialHours { get; set; }       // a SpecialWorkingHours exception on this date

        public bool IsAdditional => AdditionalShiftId.HasValue;
        public bool IsFull => !IsBlocked && Booked >= MaxPatients;
    }

    public class WeekDayDto
    {
        public DateOnly Date { get; set; }
        public bool IsToday { get; set; }
        public bool IsPast { get; set; }
        public bool OnVacation { get; set; }           // no shift runs on a vacation day
        public List<WeekOccurrenceDto> Occurrences { get; set; } = new();
    }

    public class ScheduleWeekDto
    {
        public DateOnly WeekStart { get; set; }        // Saturday
        public DateOnly WeekEnd { get; set; }          // Friday
        public List<WeekDayDto> Days { get; set; } = new();

        // The 4 stat cards
        public int OccurrenceCount { get; set; }       // occurrences that run (not blocked)
        public int SeatsBooked { get; set; }
        public int SeatsTotal { get; set; }
        public int BlockedDays { get; set; }
        public int AdditionalShifts { get; set; }
    }
}
