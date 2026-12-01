namespace MVC.BLL.DTOs.Booking;

public class DoctorListItemDto
{
    public string DoctorId { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public string? PhotoStorageKey { get; set; }
    public string SpecialtyNameAr { get; set; } = null!;
    public string SpecialtyNameEn { get; set; } = null!;
    public int YearsOfExperience { get; set; }
    public double? AverageRating { get; set; }
    public int ReviewsCount { get; set; }
}