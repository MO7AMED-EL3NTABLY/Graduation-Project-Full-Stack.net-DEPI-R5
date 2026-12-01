namespace MVC.BLL.DTOs.Booking;

public class DoctorDetailsDto
{
    public string DoctorId { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public string? PhotoStorageKey { get; set; }
    public string SpecialtyNameAr { get; set; } = null!;
    public string SpecialtyNameEn { get; set; } = null!;
    public string University { get; set; } = null!;
    public int GraduationYear { get; set; }
    public int YearsOfExperience { get; set; }
    public string? Bio { get; set; }
    public double? AverageRating { get; set; }
    public int ReviewsCount { get; set; }
    public List<DoctorLocationDto> Locations { get; set; } = new();
}