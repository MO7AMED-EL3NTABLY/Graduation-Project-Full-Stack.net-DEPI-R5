namespace MVC.BLL.DTOs.Specialties
{
    // One row in the admin specialties page
    public class SpecialtyListItemDto
    {
        public Guid SpecialtyId { get; set; }
        public string NameEn { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public int DoctorsCount { get; set; }
        public bool HasImage { get; set; }
    }
}