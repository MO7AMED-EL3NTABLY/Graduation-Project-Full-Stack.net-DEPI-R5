using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IBookingService
{
    Task<IReadOnlyList<BookableDayDto>> GetAvailabilityAsync(Guid doctorLocationId, int daysAhead = 7);
}