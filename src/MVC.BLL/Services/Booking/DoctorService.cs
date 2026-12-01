using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Accounts;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public class DoctorService : IDoctorService
{
    private readonly MediCareDbContext _context;

    public DoctorService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<PagedResult<DoctorListItemDto>> SearchAsync(DoctorSearchFilterDto filter)
    {
        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize is < 1 or > 50 ? 9 : filter.PageSize;

        // only approved doctors with active accounts are visible to patients
        var query = _context.DoctorProfiles
            .AsNoTracking()
            .Where(d => d.ApprovalStatus == ApprovalStatus.Approved && d.User.IsActive);

        if (filter.SpecialtyId.HasValue)
            query = query.Where(d => d.SpecialtyId == filter.SpecialtyId.Value);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(d => d.User.FullName.Contains(term));
        }

        var total = await query.CountAsync();
        var currentYear = DateTime.UtcNow.Year;
        var items = await query
            .OrderBy(d => d.User.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new DoctorListItemDto
            {
                DoctorId = d.DoctorId,
                FullName = d.User.FullName,
                PhotoStorageKey = d.User.ProfilePhotoStorageKey,
                SpecialtyNameAr = d.Specialty.NameAr,
                SpecialtyNameEn = d.Specialty.NameEn,
                YearsOfExperience = currentYear - d.PracticeStartYear > 0 ? currentYear - d.PracticeStartYear : 0,
                AverageRating = d.Reviews.Where(r => r.DeletedAtUtc == null).Average(r => (double?)r.Rating),
                ReviewsCount = d.Reviews.Count(r => r.DeletedAtUtc == null)
            })
            .ToListAsync();

        return new PagedResult<DoctorListItemDto>
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<DoctorDetailsDto?> GetDetailsAsync(string doctorId)
    {
        var currentYear = DateTime.UtcNow.Year;
        return await _context.DoctorProfiles
            .AsNoTracking()
            .Where(d => d.DoctorId == doctorId
                        && d.ApprovalStatus == ApprovalStatus.Approved
                        && d.User.IsActive)
            .Select(d => new DoctorDetailsDto
            {
                DoctorId = d.DoctorId,
                FullName = d.User.FullName,
                PhotoStorageKey = d.User.ProfilePhotoStorageKey,
                SpecialtyNameAr = d.Specialty.NameAr,
                SpecialtyNameEn = d.Specialty.NameEn,
                University = d.University,
                GraduationYear = d.GraduationYear,
                YearsOfExperience = currentYear - d.PracticeStartYear > 0 ? currentYear - d.PracticeStartYear : 0,
                Bio = d.Bio,
                AverageRating = d.Reviews.Where(r => r.DeletedAtUtc == null).Average(r => (double?)r.Rating),
                ReviewsCount = d.Reviews.Count(r => r.DeletedAtUtc == null),
                Locations = d.DoctorLocations
                    .Where(dl => dl.IsActive && !dl.IsDeleted)
                    .OrderBy(dl => dl.Location.Name)
                    .Select(dl => new DoctorLocationDto
                    {
                        DoctorLocationId = dl.DoctorLocationId,
                        Name = dl.Location.Name,
                        LocationType = dl.Location.LocationType,
                        City = dl.Location.City,
                        Address = dl.Location.Address,
                        VisitFee = dl.VisitFee,
                        Shifts = dl.Shifts
                            .Where(s => s.IsActive && !s.IsDeleted)
                            .OrderBy(s => s.StartTime)
                            .Select(s => new ShiftSummaryDto
                            {
                                ShiftId = s.ShiftId,
                                StartTime = s.StartTime,
                                EndTime = s.EndTime,
                                MaxPatients = s.MaxPatients,
                                Days = s.ShiftDays.Select(x => x.DayOfWeek).ToList()
                            }).ToList()
                    }).ToList()
            })
            .FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<SpecialtyDto>> GetActiveSpecialtiesAsync()
    {
        return await _context.Specialties
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.NameEn)
            .Select(s => new SpecialtyDto
            {
                SpecialtyId = s.SpecialtyId,
                NameAr = s.NameAr,
                NameEn = s.NameEn
            })
            .ToListAsync();
    }
}