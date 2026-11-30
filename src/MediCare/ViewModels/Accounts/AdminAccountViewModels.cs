using System.ComponentModel.DataAnnotations;
using MVC.BLL.DTOs.Accounts;

namespace MVC.PL.ViewModels.Accounts
{
    // The "Add admin" form
    public class CreateAdminViewModel
    {
        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100, ErrorMessage = "Full name is too long.")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter a valid email address.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter your password.")]
        [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.Message)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirm your password.")]
        [Compare(nameof(Password), ErrorMessage = "Passwords don't match.")]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    // Everything the accounts page shows: the table + the form
    public class AdminAccountsPageViewModel
    {
        public List<AccountListItemDto> Items { get; set; } = new();
        public CreateAdminViewModel Form { get; set; } = new();
    }
}