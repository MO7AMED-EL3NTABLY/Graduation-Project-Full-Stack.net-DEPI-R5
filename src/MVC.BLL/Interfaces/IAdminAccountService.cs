using MVC.BLL.Common;
using MVC.BLL.DTOs.Accounts;

namespace MVC.BLL.Interfaces
{
    // Admin management of user accounts
    public interface IAdminAccountService
    {
        Task<List<AccountListItemDto>> GetAllAsync();

        Task<ServiceResult> SetActiveAsync(string userId, bool isActive, string currentAdminId);

        Task<ServiceResult> CreateAdminAsync(CreateAdminDto dto);
    }
}