using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Clinics;
using MVC.DAL.Enums;

namespace MVC.PL.ViewModels.Clinics
{
    // The add / edit clinic form
    public class ClinicFormViewModel
    {
        public Guid? Id { get; set; } // null means a new clinic

        [Required(ErrorMessage = "Fill in all the clinic details.")]
        [StringLength(100, ErrorMessage = "The text is too long.")]
        public string Name { get; set; } = string.Empty;

        public LocationType LocationType { get; set; }

        [Required(ErrorMessage = "Fill in all the clinic details.")]
        [StringLength(50, ErrorMessage = "The text is too long.")]
        public string Governorate { get; set; } = string.Empty;

        [Required(ErrorMessage = "Fill in all the clinic details.")]
        [StringLength(50, ErrorMessage = "The text is too long.")]
        public string City { get; set; } = string.Empty;

        [Required(ErrorMessage = "Fill in all the clinic details.")]
        [StringLength(250, ErrorMessage = "The text is too long.")]
        public string Address { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter a valid visit fee.")]
        [Range(1.0, 100000.0, ErrorMessage = "Enter a valid visit fee.")]
        public decimal? VisitFee { get; set; }
    }

    // Everything the page shows: the table + the form
    public class ClinicsPageViewModel
    {
        public List<ClinicListItemDto> Items { get; set; } = new();
        public ClinicFormViewModel Form { get; set; } = new();
    }
}