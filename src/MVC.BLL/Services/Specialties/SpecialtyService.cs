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
        public const string ImagesFolder = "specialty-images";

        private readonly MediCareDbContext _db;
        private readonly IFileStorage _files;

        public SpecialtyService(MediCareDbContext db, IFileStorage files)
        {
            _db = db;
            _files = files;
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
                   DoctorsCount = s.Doctors.Count,
                   HasImage = s.ImageStorageKey != null
               })
               .ToListAsync();

        public async Task<ServiceResult> CreateAsync(string nameEn, string nameAr, FileUpload? image = null)
        {
            nameEn = (nameEn ?? string.Empty).Trim();
            nameAr = (nameAr ?? string.Empty).Trim();

            if (nameEn.Length == 0 || nameAr.Length == 0)
                return ServiceResult.Fail("Enter the specialty name in Arabic and English.");

            var imageError = FileRules.ValidateOptionalImage(image);
            if (imageError is not null)
                return ServiceResult.Fail(imageError);

            var exists = await _db.Specialties.AnyAsync(s => s.NameEn == nameEn || s.NameAr == nameAr);
            if (exists)
                return ServiceResult.Fail("This specialty already exists.");

            // The file is saved first; if the database save fails we delete it so no orphan file stays
            string? imageKey = image is { Length: > 0 } ? await _files.SaveAsync(image, ImagesFolder) : null;
            try
            {
                _db.Specialties.Add(new Specialty
                {
                    SpecialtyId = Guid.NewGuid(),
                    NameEn = nameEn,
                    NameAr = nameAr,
                    IsActive = true,
                    ImageStorageKey = imageKey
                });
                await _db.SaveChangesAsync();
            }
            catch
            {
                if (imageKey is not null)
                    _files.Delete(imageKey);
                throw;
            }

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

        public async Task<ServiceResult> UpdateAsync(Guid specialtyId, string nameEn, string nameAr, FileUpload? image = null)
        {
            nameEn = (nameEn ?? string.Empty).Trim();
            nameAr = (nameAr ?? string.Empty).Trim();

            if (nameEn.Length == 0 || nameAr.Length == 0)
                return ServiceResult.Fail("Enter the specialty name in Arabic and English.");

            var imageError = FileRules.ValidateOptionalImage(image);
            if (imageError is not null)
                return ServiceResult.Fail(imageError);

            var specialty = await _db.Specialties.FindAsync(specialtyId);
            if (specialty is null)
                return ServiceResult.Fail("Specialty not found.");

            // Same rule as Create: no two specialties with the same name (the edited one is ignored)
            var exists = await _db.Specialties.AnyAsync(s => s.SpecialtyId != specialtyId && (s.NameEn == nameEn || s.NameAr == nameAr));
            if (exists)
                return ServiceResult.Fail("This specialty already exists.");

            // A new image is saved first; if the database save fails it is deleted so no orphan file stays
            var oldKey = specialty.ImageStorageKey;
            string? newKey = image is { Length: > 0 } ? await _files.SaveAsync(image, ImagesFolder) : null;
            try
            {
                specialty.NameEn = nameEn;
                specialty.NameAr = nameAr;
                if (newKey is not null)
                    specialty.ImageStorageKey = newKey;
                await _db.SaveChangesAsync();
            }
            catch
            {
                if (newKey is not null)
                    _files.Delete(newKey);
                throw;
            }

            // The old image is deleted only after the new key is saved
            if (newKey is not null && oldKey is not null)
                _files.Delete(oldKey);

            return ServiceResult.Success();
        }

        public async Task<ServiceResult> DeleteAsync(Guid specialtyId)
        {
            var specialty = await _db.Specialties.FindAsync(specialtyId);
            if (specialty is null)
                return ServiceResult.Fail("Specialty not found.");

            // A specialty that a doctor has, or that a change request (pending or reviewed) points to, stays:
            // deleting it would break their data, so the admin deactivates it instead (Spec §5.3)
            var inUse = await _db.DoctorProfiles.AnyAsync(d => d.SpecialtyId == specialtyId)
                        || await _db.DoctorProfileChangeRequests.AnyAsync(r => r.RequestedSpecialtyId == specialtyId);
            if (inUse)
                return ServiceResult.Fail("This specialty is used by doctors, so it can't be deleted. Deactivate it instead.");

            var imageKey = specialty.ImageStorageKey;
            _db.Specialties.Remove(specialty);
            await _db.SaveChangesAsync();

            // The image file goes only after the row is deleted
            if (imageKey is not null)
                _files.Delete(imageKey);

            return ServiceResult.Success();
        }

        public async Task<StoredFile?> GetImageAsync(Guid specialtyId)
        {
            var key = await _db.Specialties
                .Where(s => s.SpecialtyId == specialtyId)
                .Select(s => s.ImageStorageKey)
                .FirstOrDefaultAsync();
            if (key is null)
                return null;

            var stream = _files.OpenRead(key);
            return stream is null ? null : new StoredFile(stream, FileRules.ContentTypeFor(key), Path.GetFileName(key));
        }
    }
}
