using MVC.BLL.DTOs;

namespace MVC.BLL.Interfaces;

public interface IHoldService
{
    Task<HoldResultDto> CreateHoldAsync(string patientId, Guid shiftId, DateOnly date);
    Task<BookingSummaryDto?> GetHoldSummaryAsync(Guid holdId, string patientId);
}