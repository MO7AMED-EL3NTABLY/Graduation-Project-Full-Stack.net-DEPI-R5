using MVC.DAL.Enums;

namespace MVC.BLL.DTOs.Clinics
{
    // One clinic in the doctor's list
    public class ClinicListItemDto
    {
        public Guid DoctorLocationId { get; set; }
        public string Name { get; set; } = null!;
        public LocationType LocationType { get; set; }
        public string Governorate { get; set; } = null!;
        public string City { get; set; } = null!;
        public string Address { get; set; } = null!;
        public decimal VisitFee { get; set; }
        public bool IsActive { get; set; }
        public int WeeklyShifts { get; set; } // Active weekly shifts at this place ("3 weekly shifts" - Figma D05)
    }

    // Data coming from the add / edit form
    public class ClinicInputDto
    {
        public string Name { get; set; } = null!;
        public LocationType LocationType { get; set; }
        public string Governorate { get; set; } = null!;
        public string City { get; set; } = null!;
        public string Address { get; set; } = null!;
        public decimal VisitFee { get; set; }
    }
}