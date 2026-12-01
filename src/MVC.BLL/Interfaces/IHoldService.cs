using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IHoldService
{
    // shiftId is an AdditionalShiftId when isAdditional is true
    Task<HoldResultDto> CreateHoldAsync(string patientId, Guid shiftId, DateOnly date, bool isAdditional = false);
    Task<BookingSummaryDto?> GetHoldSummaryAsync(Guid holdId, string patientId);
}