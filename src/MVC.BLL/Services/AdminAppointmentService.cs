using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services;

public class AdminAppointmentService : IAdminAppointmentService
{
    private readonly MediCareDbContext _context;

    public AdminAppointmentService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<AdminAppointmentsResultDto> SearchAsync(AdminAppointmentFilterDto filter)
    {
        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize is < 1 or > 100 ? 15 : filter.PageSize;

        var query = _context.Appointments
            .AsNoTracking()
            .Where(a => a.ShiftId != null);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(a => a.Patient.User.FullName.Contains(term)
                                     || a.Doctor.User.FullName.Contains(term));
        }

        if (filter.Date.HasValue)
            query = query.Where(a => a.AppointmentDate == filter.Date.Value);

        // counters per status (before the status filter, so they stay visible)
        var counts = await query
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        if (filter.Status.HasValue)
            query = query.Where(a => a.Status == filter.Status.Value);

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(a => a.AppointmentDate)
            .ThenByDescending(a => a.BookedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AdminAppointmentItemDto
            {
                AppointmentId = a.AppointmentId,
                PatientName = a.Patient.User.FullName,
                DoctorName = a.Doctor.User.FullName,
                LocationName = a.Shift!.DoctorLocation.Location.Name,
                Date = a.AppointmentDate,
                StartTime = a.Shift!.StartTime,
                EndTime = a.Shift!.EndTime,
                VisitFee = a.VisitFee,
                Status = a.Status,
                CancellationReason = a.CancellationReason,
                // turn = active appointments booked before you in the same shift and day + 1
                TurnNumber = a.Status == AppointmentStatus.Cancelled
                    ? 0
                    : _context.Appointments.Count(x =>
                          x.ShiftId == a.ShiftId
                          && x.AppointmentDate == a.AppointmentDate
                          && x.Status != AppointmentStatus.Cancelled
                          && x.BookedAtUtc < a.BookedAtUtc) + 1
            })
            .ToListAsync();

        int CountOf(AppointmentStatus s) => counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0;

        return new AdminAppointmentsResultDto
        {
            Items = new PagedResult<AdminAppointmentItemDto>
            {
                Items = items,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            },
            Confirmed = CountOf(AppointmentStatus.Confirmed),
            Completed = CountOf(AppointmentStatus.Completed),
            Cancelled = CountOf(AppointmentStatus.Cancelled),
            Missed = CountOf(AppointmentStatus.Missed)
        };
    }
}