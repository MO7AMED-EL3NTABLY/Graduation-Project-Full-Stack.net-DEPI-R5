using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs.Schedule;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Schedule
{
    // Figma D06 "This week": every occurrence of the doctor's active shifts at active places in one week
    // (Saturday to Friday, Cairo dates), with ShiftExceptions and vacations applied (Spec §6.3, §6.4)
    public class ScheduleWeekService : IScheduleWeekService
    {
        private readonly MediCareDbContext _db;

        public ScheduleWeekService(MediCareDbContext db)
        {
            _db = db;
        }

        public async Task<ScheduleWeekDto> GetWeekAsync(string doctorId, DateOnly? anyDay = null)
        {
            var today = CairoTime.Today();
            var day = anyDay ?? today;

            // The week starts on Saturday: Sat = 0, Sun = 1, ..., Fri = 6
            var weekStart = day.AddDays(-(((int)day.DayOfWeek + 1) % 7));
            var weekEnd = weekStart.AddDays(6);

            var shifts = await _db.Shifts
                .AsNoTracking()
                .Where(s => s.IsActive && !s.IsDeleted
                            && s.DoctorLocation.DoctorId == doctorId
                            && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted)
                .Select(s => new
                {
                    s.ShiftId,
                    ClinicName = s.DoctorLocation.Location.Name,
                    s.DoctorLocation.Location.LocationType,
                    s.StartTime,
                    s.EndTime,
                    s.MaxPatients,
                    Days = s.ShiftDays.Select(d => d.DayOfWeek).ToList()
                })
                .ToListAsync();

            var extras = await _db.AdditionalShifts
                .AsNoTracking()
                .Where(s => s.IsActive && !s.IsDeleted
                            && s.DoctorLocation.DoctorId == doctorId
                            && s.DoctorLocation.IsActive && !s.DoctorLocation.IsDeleted
                            && s.ShiftDate >= weekStart && s.ShiftDate <= weekEnd)
                .Select(s => new
                {
                    s.AdditionalShiftId,
                    s.ShiftDate,
                    ClinicName = s.DoctorLocation.Location.Name,
                    s.DoctorLocation.Location.LocationType,
                    s.StartTime,
                    s.EndTime,
                    s.MaxPatients
                })
                .ToListAsync();

            var shiftIds = shifts.Select(s => s.ShiftId).ToList();
            var exceptions = await _db.ShiftExceptions
                .AsNoTracking()
                .Where(e => shiftIds.Contains(e.ShiftId) && e.ExceptionDate >= weekStart && e.ExceptionDate <= weekEnd)
                .Select(e => new { e.ShiftId, e.ExceptionDate, e.ExceptionType, e.StartTime, e.EndTime })
                .ToListAsync();

            var vacations = await _db.VacationDays
                .AsNoTracking()
                .Where(v => v.DoctorId == doctorId && v.StartDate <= weekEnd && v.EndDate >= weekStart)
                .Select(v => new { v.StartDate, v.EndDate })
                .ToListAsync();

            // Seats taken: every appointment except Cancelled (Confirmed, Completed, Missed)
            var booked = await _db.Appointments
                .AsNoTracking()
                .Where(a => a.DoctorId == doctorId
                            && a.AppointmentDate >= weekStart && a.AppointmentDate <= weekEnd
                            && a.Status != AppointmentStatus.Cancelled)
                .GroupBy(a => new { a.ShiftId, a.AdditionalShiftId, a.AppointmentDate })
                .Select(g => new { g.Key.ShiftId, g.Key.AdditionalShiftId, g.Key.AppointmentDate, Count = g.Count() })
                .ToListAsync();

            var week = new ScheduleWeekDto { WeekStart = weekStart, WeekEnd = weekEnd };

            for (var date = weekStart; date <= weekEnd; date = date.AddDays(1))
            {
                var weekDay = new WeekDayDto
                {
                    Date = date,
                    IsToday = date == today,
                    IsPast = date < today,
                    OnVacation = vacations.Any(v => v.StartDate <= date && v.EndDate >= date)
                };
                week.Days.Add(weekDay);

                // A vacation covers all places and all shift types
                if (weekDay.OnVacation)
                    continue;

                foreach (var s in shifts.Where(s => s.Days.Contains(date.DayOfWeek)))
                {
                    var exception = exceptions.FirstOrDefault(e => e.ShiftId == s.ShiftId && e.ExceptionDate == date);
                    var special = exception is { ExceptionType: ShiftExceptionType.SpecialWorkingHours, StartTime: not null, EndTime: not null };

                    weekDay.Occurrences.Add(new WeekOccurrenceDto
                    {
                        ShiftId = s.ShiftId,
                        ClinicName = s.ClinicName,
                        LocationType = s.LocationType,
                        StartTime = special ? exception!.StartTime!.Value : s.StartTime,
                        EndTime = special ? exception!.EndTime!.Value : s.EndTime,
                        MaxPatients = s.MaxPatients,
                        Booked = booked.FirstOrDefault(b => b.ShiftId == s.ShiftId && b.AppointmentDate == date)?.Count ?? 0,
                        IsBlocked = exception?.ExceptionType == ShiftExceptionType.Blocked,
                        IsSpecialHours = special
                    });
                }

                foreach (var x in extras.Where(x => x.ShiftDate == date))
                {
                    weekDay.Occurrences.Add(new WeekOccurrenceDto
                    {
                        AdditionalShiftId = x.AdditionalShiftId,
                        ClinicName = x.ClinicName,
                        LocationType = x.LocationType,
                        StartTime = x.StartTime,
                        EndTime = x.EndTime,
                        MaxPatients = x.MaxPatients,
                        Booked = booked.FirstOrDefault(b => b.AdditionalShiftId == x.AdditionalShiftId)?.Count ?? 0
                    });
                }

                weekDay.Occurrences = weekDay.Occurrences.OrderBy(o => o.StartTime).ToList();
            }

            var all = week.Days.SelectMany(d => d.Occurrences).ToList();
            var running = all.Where(o => !o.IsBlocked).ToList();

            week.OccurrenceCount = running.Count;
            week.SeatsBooked = running.Sum(o => o.Booked);
            week.SeatsTotal = running.Sum(o => o.MaxPatients);
            week.BlockedDays = all.Count(o => o.IsBlocked);
            week.AdditionalShifts = all.Count(o => o.IsAdditional);

            return week;
        }
    }
}
