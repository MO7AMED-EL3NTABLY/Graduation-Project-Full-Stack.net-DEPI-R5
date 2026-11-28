using Microsoft.EntityFrameworkCore;
using MVC.BLL.Common;
using MVC.BLL.DTOs.Specialties;
using MVC.BLL.Interfaces;
using MVC.DAL.Dbcontexts;
using MVC.DAL.Entities.Accounts;

namespace MVC.BLL.Services.Specialties
{
    public class SpecialtyService : ISpecialtyService
    {
        private readonly MediCareDbContext _db;

        public SpecialtyService(MediCareDbContext db)
        {
            _db = db;
        }

        public Task<List<SpecialtyListItemDto>> GetAllAsync() =>
            _db.Specialties
               .OrderBy(s => s.NameEn)
               .Select(s => new SpecialtyListItemDto
               {
                   SpecialtyId = s.SpecialtyId,
                   NameEn = s.NameEn,
                   NameAr = s.NameAr,
                   IsActive = s.IsActive,
                   DoctorsCount = s.Doctors.Count
               })
               .ToListAsync();

        public async Task<ServiceResult> CreateAsync(string nameEn, string nameAr)
        {
            nameEn = (nameEn ?? string.Empty).Trim();
            nameAr = (nameAr ?? string.Empty).Trim();

            if (nameEn.Length == 0 || nameAr.Length == 0)
                return ServiceResult.Fail("Enter the specialty name in Arabic and English.");

            var exists = await _db.Specialties.AnyAsync(s => s.NameEn == nameEn || s.NameAr == nameAr);
            if (exists)
                return ServiceResult.Fail("This specialty already exists.");

            _db.Specialties.Add(new Specialty
            {
                SpecialtyId = Guid.NewGuid(),
                NameEn = nameEn,
                NameAr = nameAr,
                IsActive = true
            });
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> SetActiveAsync(Guid specialtyId, bool isActive)
        {
            var specialty = await _db.Specialties.FindAsync(specialtyId);
            if (specialty is null)
                return ServiceResult.Fail("Specialty not found.");

            specialty.IsActive = isActive;
            await _db.SaveChangesAsync();

            return ServiceResult.Success();
        }
    }
}