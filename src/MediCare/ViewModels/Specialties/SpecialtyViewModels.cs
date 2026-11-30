using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Specialties;

namespace MVC.PL.ViewModels.Specialties
{
    // The "add specialty" form
    public class AddSpecialtyViewModel
    {
        [Required(ErrorMessage = "Enter the specialty name in Arabic and English.")]
        public string NameEn { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter the specialty name in Arabic and English.")]
        public string NameAr { get; set; } = string.Empty;

        // Optional - the specialty card image (JPG/PNG up to 5 MB)
        public Microsoft.AspNetCore.Http.IFormFile? Image { get; set; }
    }

    // Everything the page shows: the table + the form
    public class SpecialtiesPageViewModel
    {
        public List<SpecialtyListItemDto> Items { get; set; } = new();
        public AddSpecialtyViewModel NewSpecialty { get; set; } = new();
    }
}