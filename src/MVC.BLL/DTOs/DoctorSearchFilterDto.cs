namespace MVC.BLL.DTOs;

public class DoctorSearchFilterDto
{
    public string? Search { get; set; }
    public Guid? SpecialtyId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 9;
}