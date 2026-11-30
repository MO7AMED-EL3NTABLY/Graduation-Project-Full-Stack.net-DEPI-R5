namespace MVC.BLL.DTOs;

public class SpecialtyDto
{
    public Guid SpecialtyId { get; set; }
    public string NameAr { get; set; } = null!;
    public string NameEn { get; set; } = null!;
    public string? ImageStorageKey { get; set; }
}