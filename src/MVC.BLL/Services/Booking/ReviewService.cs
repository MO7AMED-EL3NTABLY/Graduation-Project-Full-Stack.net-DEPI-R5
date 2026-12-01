using Microsoft.EntityFrameworkCore;
using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Booking;
using MVC.DAL.Enums;

namespace MVC.BLL.Services.Booking;

public class ReviewService : IReviewService
{
    private readonly MediCareDbContext _context;

    public ReviewService(MediCareDbContext context)
    {
        _context = context;
    }

    public async Task<RateContextDto?> GetRateContextAsync(string patientId, string doctorId)
    {
        var doctor = await _context.DoctorProfiles
            .AsNoTracking()
            .Where(d => d.DoctorId == doctorId
                        && d.ApprovalStatus == ApprovalStatus.Approved
                        && d.User.IsActive)
            .Select(d => new
            {
                d.DoctorId,
                Name = d.User.FullName,
                Specialty = d.Specialty.NameEn
            })
            .FirstOrDefaultAsync();

        if (doctor is null) return null;

        // all the non-deleted ratings of this doctor
        var ratings = await _context.Reviews
            .AsNoTracking()
            .Where(r => r.DoctorId == doctorId && r.DeletedAtUtc == null)
            .Select(r => r.Rating)
            .ToListAsync();

        var mine = await _context.Reviews
            .AsNoTracking()
            .Where(r => r.PatientId == patientId && r.DoctorId == doctorId && r.DeletedAtUtc == null)
            .Select(r => new { r.Rating })
            .FirstOrDefaultAsync();

        return new RateContextDto
        {
            DoctorId = doctor.DoctorId,
            DoctorName = doctor.Name,
            SpecialtyName = doctor.Specialty,
            AverageRating = ratings.Count > 0 ? ratings.Average() : null,
            ReviewsCount = ratings.Count,
            CanRate = await HasCompletedVisitAsync(patientId, doctorId),
            MyRating = mine is null ? null : mine.Rating
        };
    }

    // Create the rating, or update it if the patient already rated this doctor
    public async Task<RateResultDto> SaveRatingAsync(string patientId, string doctorId, int rating)
    {
        if (rating < 1 || rating > 5)
            return Fail("Please choose between 1 and 5 stars.");

        var doctorExists = await _context.DoctorProfiles
            .AnyAsync(d => d.DoctorId == doctorId && d.ApprovalStatus == ApprovalStatus.Approved);

        if (!doctorExists)
            return Fail("Doctor not found.");

        // rating starts after the patient's first Completed visit with this doctor
        if (!await HasCompletedVisitAsync(patientId, doctorId))
            return Fail("You can rate this doctor after your first completed visit.");

        var existing = await _context.Reviews
            .FirstOrDefaultAsync(r => r.PatientId == patientId
                                      && r.DoctorId == doctorId
                                      && r.DeletedAtUtc == null);

        var now = DateTimeOffset.UtcNow;

        if (existing is null)
        {
            _context.Reviews.Add(new Review
            {
                ReviewId = Guid.NewGuid(),
                PatientId = patientId,
                DoctorId = doctorId,
                Rating = rating,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
        }
        else
        {
            existing.Rating = rating;
            existing.UpdatedAtUtc = now;
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Fail("We could not save your rating. Please try again.");
        }

        return new RateResultDto { Success = true };
    }

    // Soft delete: only the owner can remove his own rating
    public async Task<RateResultDto> DeleteRatingAsync(string patientId, string doctorId)
    {
        var existing = await _context.Reviews
            .FirstOrDefaultAsync(r => r.PatientId == patientId
                                      && r.DoctorId == doctorId
                                      && r.DeletedAtUtc == null);

        if (existing is null)
            return Fail("You have no rating to remove.");

        existing.DeletedAtUtc = DateTimeOffset.UtcNow;
        await _context.SaveChangesAsync();

        return new RateResultDto { Success = true };
    }

    private Task<bool> HasCompletedVisitAsync(string patientId, string doctorId) =>
        _context.Appointments.AnyAsync(a =>
            a.PatientId == patientId
            && a.DoctorId == doctorId
            && a.Status == AppointmentStatus.Completed);

    private static RateResultDto Fail(string message) =>
        new() { Success = false, Error = message };
}