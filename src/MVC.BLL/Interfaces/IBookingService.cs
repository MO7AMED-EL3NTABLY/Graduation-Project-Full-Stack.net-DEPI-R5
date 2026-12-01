using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IBookingService
{
    Task<IReadOnlyList<BookableDayDto>> GetAvailabilityAsync(Guid doctorLocationId, int daysAhead = 7);
}