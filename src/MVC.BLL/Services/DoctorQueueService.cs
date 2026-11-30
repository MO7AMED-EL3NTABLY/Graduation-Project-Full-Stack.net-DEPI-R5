using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

public class DoctorQueueService : IDoctorQueueService
{
    private readonly MediCareDbContext _context;
    private readonly IChatService _chatService;

    public DoctorQueueService(MediCareDbContext context, IChatService chatService)
    {
        _context = context;
        _chatService = chatService;
    }

    public async Task<DoctorQueueDto> GetTodayQueueAsync(string doctorId)
    {
        var today = DateOnly.FromDateTime(CairoTime.Now().DateTime);

        var rows = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == doctorId && a.AppointmentDate == today && a.ShiftId != null)
            .Select(a => new
            {
                a.AppointmentId,
                a.ShiftId,
                a.Status,
                a.BookedAtUtc,
                PatientName = a.Patient.User.FullName,
                LocationName = a.Shift!.DoctorLocation.Location.Name,
                StartTime = a.Shift!.StartTime,
                EndTime = a.Shift!.EndTime,
                MaxPatients = a.Shift!.MaxPatients
            })
            .ToListAsync();

        var result = new DoctorQueueDto { Date = today };

        foreach (var group in rows.GroupBy(r => r.ShiftId).OrderBy(g => g.First().StartTime))
        {
            var first = group.First();
            var shift = new QueueShiftDto
            {
                ShiftId = group.Key!.Value,
                LocationName = first.LocationName,
                StartTime = first.StartTime,
                EndTime = first.EndTime,
                MaxPatients = first.MaxPatients
            };

            // active patients first, in booking order: that is the turn number
            var turn = 1;
            foreach (var r in group.Where(r => r.Status != AppointmentStatus.Cancelled).OrderBy(r => r.BookedAtUtc))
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
            foreach (var r in group.Where(r => r.Status == AppointmentStatus.Cancelled).OrderBy(r => r.BookedAtUtc))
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

    // The doctor finishes the visit: Confirmed becomes Completed and opens chat thread
    public async Task<(bool Success, string? Error)> CompleteAsync(string doctorId, Guid appointmentId)
    {
        var today = DateOnly.FromDateTime(CairoTime.Now().DateTime);

        // a doctor can only complete his own appointments
        var appointment = await _context.Appointments
            .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId && a.DoctorId == doctorId);

        if (appointment is null)
            return (false, "Appointment not found.");

        if (appointment.Status != AppointmentStatus.Confirmed)
            return (false, "Only confirmed appointments can be completed.");

        if (appointment.AppointmentDate != today)
            return (false, "Only today's appointments can be completed.");

        appointment.Status = AppointmentStatus.Completed;
        appointment.CompletedAtUtc = DateTimeOffset.UtcNow;

        // Automatically open the permanent Doctor <-> Patient chat thread
        await _chatService.EnsureThreadAfterCompletedAppointmentAsync(
            appointment.PatientId,
            doctorId,
            saveChanges: false);

        await _context.SaveChangesAsync();

        return (true, null);
    }
}