using System.ComponentModel.DataAnnotations;

namespace Ems.Application;

public static class Roles
{
    public const string Participant = "Participant",
        Organiser = "Organiser",
        SuperAdmin = "SuperAdmin";
}

public record Credentials(
    [property: Required, EmailAddress, MaxLength(254)] string Email,
    [property: Required, MaxLength(128)] string Password
);

public record Registration(
    [property: Required, MaxLength(100)] string FullName,
    string Email,
    string Password
) : Credentials(Email, Password);

public record ProfileEdit(
    [property: Required, MaxLength(100)] string FullName,
    [property: Phone, MaxLength(30)] string? Phone
);

public record RefreshRequest([property: Required, MaxLength(128)] string RefreshToken);

public record EmailRequest([property: Required, EmailAddress] string Email);

public record ResetRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required] string Token,
    [property: Required, MaxLength(128)] string NewPassword
);

public record PasswordEdit(
    [property: Required] string CurrentPassword,
    [property: Required, MaxLength(128)] string NewPassword
);

public interface IEmailSender
{
    Task SendResetAsync(string address, string code);
}
