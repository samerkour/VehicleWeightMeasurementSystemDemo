using System.ComponentModel.DataAnnotations;

namespace VehicleWeightMeasurementSystem.Web.Models.Account;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "نام کاربری را وارد کنید.")]
    [StringLength(128, ErrorMessage = "نام کاربری بیش از حد طولانی است.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "رمز عبور را وارد کنید.")]
    [StringLength(256, ErrorMessage = "رمز عبور بیش از حد طولانی است.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}
