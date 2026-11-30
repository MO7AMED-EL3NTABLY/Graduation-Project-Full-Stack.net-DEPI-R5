using MVC.BLL.Common;
using MVC.BLL.DTOs.Specialties;

namespace MVC.BLL.Interfaces
{
    // Admin management of medical specialties
    public interface ISpecialtyService
    {
        Task<List<SpecialtyListItemDto>> GetAllAsync();

        // image is optional (Specialties.ImageStorageKey is nullable)
        Task<ServiceResult> CreateAsync(string nameEn, string nameAr, FileUpload? image = null);

        Task<ServiceResult> SetActiveAsync(Guid specialtyId, bool isActive);

        // Edit (Figma A04 "Edit"): both names, and the image when a new one is chosen
        Task<ServiceResult> UpdateAsync(Guid specialtyId, string nameEn, string nameAr, FileUpload? image = null);

        // Delete - only a specialty no doctor and no change request uses (otherwise deactivate it).
        // Not in Spec §5.3 (create/edit/activate/deactivate): added at the team's request (2026-11-30)
        Task<ServiceResult> DeleteAsync(Guid specialtyId);

        // The image file for the endpoint /files/specialty/{id} (public: it shows on specialty cards)
        Task<StoredFile?> GetImageAsync(Guid specialtyId);
    }
}
