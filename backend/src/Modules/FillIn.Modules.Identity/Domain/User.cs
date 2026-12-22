using FillIn.Shared;
using Microsoft.AspNetCore.Identity;

namespace FillIn.Modules.Identity.Domain;

/// <summary>
/// A FillIn account. Users register with an email, a phone number, or both (at least one,
/// enforced by the database). Email, phone, password hash, lockout and the verification flags
/// come from ASP.NET Core Identity: EmailConfirmed is stored as email_verified and
/// PhoneNumberConfirmed as phone_verified. UserName is an internal id, never shown or used to log in.
/// </summary>
public class User : IdentityUser<Guid>
{
    public User()
    {
        Id = Guid.CreateVersion7();
        UserName = Id.ToString("N");
    }

    public required string Name { get; set; }

    /// <summary>Only for padel players; null until the player sets it.</summary>
    public PadelCategory? PadelCategory { get; set; }

    /// <summary>Mercado Pago alias or CBU/CVU that other players can transfer to.</summary>
    public string? PaymentAlias { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Storage key of the profile photo (IFileStorage), e.g. "avatars/{userId}/{id}.jpg". Null: placeholder.</summary>
    public string? AvatarKey { get; set; }
}
