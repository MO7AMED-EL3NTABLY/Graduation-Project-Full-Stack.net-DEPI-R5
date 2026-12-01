namespace MVC.BLL.DTOs.Booking;

public class RateContextDto
{
    public string DoctorId { get; set; } = null!;
    public string DoctorName { get; set; } = null!;
    public string SpecialtyName { get; set; } = null!;
    public double? AverageRating { get; set; }
    public int ReviewsCount { get; set; }
    public bool CanRate { get; set; }     // true after the first Completed visit
    public int? MyRating { get; set; }    // the patient's current rating, if any
}

public class RateResultDto
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}