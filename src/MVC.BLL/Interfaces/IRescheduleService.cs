using MVC.BLL.DTOs;
using MVC.BLL.DTOs.Booking;

namespace MVC.BLL.Interfaces;

public interface IRescheduleService
{
    Task<RescheduleContextDto?> GetContextAsync(Guid appointmentId, string patientId);
    // shiftId is an AdditionalShiftId when isAdditional is true
    Task<HoldResultDto> CreateHoldAsync(string patientId, Guid appointmentId, Guid shiftId, DateOnly date, bool isAdditional = false);
    Task<RescheduleSummaryDto?> GetSummaryAsync(Guid holdId, string patientId);
    Task<ConfirmResultDto> ConfirmAsync(Guid holdId, string patientId);
}