using Microsoft.EntityFrameworkCore;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public static class ScheduleRules
{
    // Returns the real times of a weekly shift on a date.
    // null = the shift does not run that day (doctor on vacation, or the shift is blocked).
    public static async Task<(TimeOnly Start, TimeOnly End)?> GetEffectiveTimesAsync(
        MediCareDbContext context, Guid shiftId, string doctorId, DateOnly date,
        TimeOnly defaultStart, TimeOnly defaultEnd)
    {
        var onVacation = await context.VacationDays
            .AnyAsync(v => v.DoctorId == doctorId && v.StartDate <= date && v.EndDate >= date);

        if (onVacation) return null;

        var exception = await context.ShiftExceptions
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.ShiftId == shiftId && e.ExceptionDate == date);

        if (exception is null) return (defaultStart, defaultEnd);

        if (exception.ExceptionType == ShiftExceptionType.Blocked) return null;

        if (exception.StartTime.HasValue && exception.EndTime.HasValue)
            return (exception.StartTime.Value, exception.EndTime.Value);

        return (defaultStart, defaultEnd);
    }
}