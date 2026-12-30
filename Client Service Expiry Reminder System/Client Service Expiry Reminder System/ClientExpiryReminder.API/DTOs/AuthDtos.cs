using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Helpers;


namespace ClientExpiryReminder.API.DTOs;

/// <summary>Body of <c>POST /api/auth/login</c>.</summary>
public class LoginRequest
{
    [Required(ErrorMessage = "Email address is required.")]
    [StringLength(256, ErrorMessage = "Email address must be at most 256 characters.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(PasswordRules.MaxLength, ErrorMessage = PasswordRules.TooLong)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>A successful sign-in: send <see cref="Token"/> as <c>Authorization: Bearer …</c>.</summary>
public class LoginResultDto
{
    public string Token { get; init; } = string.Empty;
    public DateTime ExpiresAt { get; init; }
    public UserDto User { get; init; } = new();
}

/// <summary>Body of <c>POST /api/auth/change-password</c>.</summary>
public class ChangePasswordRequest
{
    [Required(ErrorMessage = "Current password is required.")]
    [StringLength(PasswordRules.MaxLength, ErrorMessage = PasswordRules.TooLong)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(PasswordRules.MaxLength, MinimumLength = PasswordRules.MinLength, ErrorMessage = PasswordRules.WrongLength)]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>Someone who can sign in. Never carries the password or its hash.</summary>
public class UserDto
{
    public int Id { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;

    /// <summary><c>SuperAdmin</c> or <c>User</c>.</summary>
    public string Role { get; init; } = string.Empty;

    public bool IsActive { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>Body of <c>PUT /api/users/{id}</c>.</summary>
public class UserUpdateRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Name must be 2 to 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    /// <summary>Used to sign in; unique.</summary>
    [Required(ErrorMessage = "Email address is required.")]
    [StringLength(256, ErrorMessage = "Email address must be at most 256 characters.")]
    [RegularExpression(ValidationRules.EmailPattern, ErrorMessage = ValidationMessages.InvalidEmail)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Role is required.")]
    [AllowedValues(Models.Role.SuperAdmin, Models.Role.User, ErrorMessage = "Choose User or Super admin.")]
    public string Role { get; set; } = Models.Role.User;

    /// <summary>False: the person can no longer sign in, and is signed out at once.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>Body of <c>POST /api/users</c>.</summary>
public class UserCreateRequest : UserUpdateRequest
{
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(PasswordRules.MaxLength, MinimumLength = PasswordRules.MinLength, ErrorMessage = PasswordRules.WrongLength)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>Body of <c>POST /api/users/{id}/reset-password</c>.</summary>
public class ResetPasswordRequest
{
    [Required(ErrorMessage = "New password is required.")]
    [StringLength(PasswordRules.MaxLength, MinimumLength = PasswordRules.MinLength, ErrorMessage = PasswordRules.WrongLength)]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>Password length limits, shared by the requests above and the start-up seeding.</summary>
public static class PasswordRules
{
    public const int MinLength = 8;
    public const int MaxLength = 128;
    public const string WrongLength = "Password must be 8 to 128 characters.";
    public const string TooLong = "Password must be at most 128 characters.";
}
