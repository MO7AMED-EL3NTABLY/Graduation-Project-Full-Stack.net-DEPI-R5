using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

// Today's queue for the doctor. Completing a visit is NOT done here: an appointment becomes Completed
// only through a prescription action (New / Renew / Finish) on the visit page (Spec §7.7, §8.1).
public class DoctorQueueService : IDoctorQueueService
{
    private readonly MediCareDbContext _context;

    public DoctorQueueService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<DoctorQueueDto> GetTodayQueueAsync(string doctorId)
    {
        var today = CairoTime.Today();

        // weekly and extra shifts (exactly one of ShiftId / AdditionalShiftId is set)
        var rows = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == doctorId && a.AppointmentDate == today)
            .Select(a => new
            {
                a.AppointmentId,
                a.ShiftId,
                a.AdditionalShiftId,
                a.Status,
                a.BookedAtUtc,
                PatientName = a.Patient.User.FullName,
                LocationName = a.Shift != null
                    ? a.Shift.DoctorLocation.Location.Name
                    : a.AdditionalShift!.DoctorLocation.Location.Name,
                StartTime = a.Shift != null ? a.Shift.StartTime : a.AdditionalShift!.StartTime,
                EndTime = a.Shift != null ? a.Shift.EndTime : a.AdditionalShift!.EndTime,
                MaxPatients = a.Shift != null ? a.Shift.MaxPatients : a.AdditionalShift!.MaxPatients
            })
            .ToListAsync();

        // today's special working hours of the weekly shifts
        var shiftIds = rows.Where(r => r.ShiftId != null).Select(r => r.ShiftId!.Value).Distinct().ToList();
        var specialHours = await _context.ShiftExceptions
            .AsNoTracking()
            .Where(e => shiftIds.Contains(e.ShiftId) && e.ExceptionDate == today
                        && e.ExceptionType == ShiftExceptionType.SpecialWorkingHours
                        && e.StartTime != null && e.EndTime != null)
            .Select(e => new { e.ShiftId, Start = e.StartTime!.Value, End = e.EndTime!.Value })
            .ToListAsync();

        var result = new DoctorQueueDto { Date = today };

        var groups = rows
            .GroupBy(r => new { r.ShiftId, r.AdditionalShiftId })
            .Select(g =>
            {
                var first = g.First();
                var special = first.ShiftId is null ? null : specialHours.FirstOrDefault(e => e.ShiftId == first.ShiftId);
                return new
                {
                    Rows = g,
                    First = first,
                    Start = special?.Start ?? first.StartTime,
                    End = special?.End ?? first.EndTime
                };
            })
            .OrderBy(g => g.Start);

        foreach (var group in groups)
        {
            var shift = new QueueShiftDto
            {
                ShiftId = group.First.ShiftId ?? group.First.AdditionalShiftId!.Value,
                IsAdditional = group.First.AdditionalShiftId.HasValue,
                LocationName = group.First.LocationName,
                StartTime = group.Start,
                EndTime = group.End,
                MaxPatients = group.First.MaxPatients
            };

            // active patients first, in booking order: that is the turn number
            var turn = 1;
            foreach (var r in group.Rows.Where(r => r.Status != AppointmentStatus.Cancelled).OrderBy(r => r.BookedAtUtc))
            {
                shift.Patients.Add(new QueueItemDto
                {
                    AppointmentId = r.AppointmentId,
                    PatientName = r.PatientName,
                    TurnNumber = turn++,
                    Status = r.Status
                });
            }

            // cancelled bookings at the end, without a turn
            foreach (var r in group.Rows.Where(r => r.Status == AppointmentStatus.Cancelled).OrderBy(r => r.BookedAtUtc))
            {
                shift.Patients.Add(new QueueItemDto
                {
                    AppointmentId = r.AppointmentId,
                    PatientName = r.PatientName,
                    TurnNumber = 0,
                    Status = r.Status
                });
            }

            result.Shifts.Add(shift);
        }

        return result;
    }
}
