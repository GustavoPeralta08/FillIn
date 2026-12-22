using FillIn.Modules.Identity.Domain;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.Identity;

namespace FillIn.Modules.Identity.Application;

/// <summary>Every expected Identity failure, with the message the user sees (es-AR).</summary>
internal static class IdentityErrors
{
    public static readonly Error InvalidName =
        Error.Validation("invalid_name", "Ingresá tu nombre (entre 2 y 120 caracteres).");

    public static readonly Error EmailOrPhoneRequired =
        Error.Validation("email_or_phone_required", "Ingresá un email o un teléfono.");

    /// <summary>No SMS provider: the account is verified by email, so it needs one.</summary>
    public static readonly Error EmailRequired =
        Error.Validation("email_required", "Ingresá tu email: lo usamos para verificar tu cuenta.");

    public static readonly Error SmsUnavailable =
        Error.Conflict("sms_unavailable", "Por ahora no podemos mandar SMS, así que no hace falta verificar el celular.");

    /// <summary>With SMS available a phone only changes through its code (contact/change), so it stays verified.</summary>
    public static readonly Error PhoneNeedsCode =
        Error.Conflict("phone_needs_code", "Para cambiar el celular te mandamos un código por SMS.");

    public static readonly Error ContactRequired =
        Error.Validation("contact_required", "Tu cuenta necesita un email o un celular: no podés borrar el único que tenés.");

    public static readonly Error InvalidEmail =
        Error.Validation("invalid_email", "El email no es válido.");

    public static readonly Error InvalidPhone =
        Error.Validation("invalid_phone", "Ingresá el teléfono con código de país, por ejemplo +5493511234567.");

    public static readonly Error EmailTaken =
        Error.Conflict("email_taken", "Ya existe una cuenta con ese email.");

    public static readonly Error PhoneTaken =
        Error.Conflict("phone_taken", "Ya existe una cuenta con ese teléfono.");

    public static readonly Error InvalidCredentials =
        Error.Unauthorized("invalid_credentials", "El email, el teléfono o la contraseña no son correctos.");

    public static Error LockedOut(TimeSpan duration) =>
        Error.Locked("locked_out",
            $"Bloqueamos la cuenta por demasiados intentos fallidos. Probá de nuevo en {duration.TotalMinutes:0} minutos.");

    public static readonly Error InvalidResetToken =
        Error.Validation("invalid_reset_token", "El enlace para elegir una contraseña nueva no es válido o venció. Pedí uno nuevo.");

    public static readonly Error InvalidTwoFactorChallenge =
        Error.Unauthorized("two_factor_challenge_invalid", "La verificación venció. Iniciá sesión de nuevo.");

    public static readonly Error InvalidTwoFactorCode =
        Error.Unauthorized("invalid_two_factor_code", "El código no es correcto. Probá con el código actual de tu app de autenticación.");

    public static readonly Error TwoFactorAlreadyEnabled =
        Error.Conflict("two_factor_already_enabled", "Ya activaste la verificación en dos pasos.");

    public static readonly Error TwoFactorNotEnabled =
        Error.Conflict("two_factor_not_enabled", "La verificación en dos pasos no está activada.");

    public static readonly Error TwoFactorSetupNotStarted =
        Error.Conflict("two_factor_setup_not_started", "Primero generá la clave para tu app de autenticación.");

    public static readonly Error TwoFactorRequiredForRole =
        Error.Forbidden("two_factor_required_for_role", "Las cuentas de clubes y administración tienen que usar la verificación en dos pasos.");

    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("invalid_refresh_token", "Tu sesión expiró. Iniciá sesión de nuevo.");

    public static readonly Error AvatarRequired =
        Error.Validation("avatar_required", "Elegí una foto.");

    public static Error AvatarTooLarge(int maxBytes) =>
        Error.Validation("avatar_too_large", $"La foto pesa demasiado. El máximo es {maxBytes / (1024 * 1024)} MB.");

    public static readonly Error InvalidAvatarType =
        Error.Validation("invalid_avatar_type", "La foto tiene que ser JPG, PNG o WebP.");

    public static readonly Error UserNotFound =
        Error.NotFound("user_not_found", "No encontramos tu cuenta.");

    public static Error OtpNoDestination(OtpChannel channel) => channel == OtpChannel.Email
        ? Error.Validation("otp_no_destination", "Tu cuenta no tiene un email cargado.")
        : Error.Validation("otp_no_destination", "Tu cuenta no tiene un teléfono cargado.");

    public static Error OtpAlreadyVerified(OtpChannel channel) => channel == OtpChannel.Email
        ? Error.Conflict("otp_already_verified", "Tu email ya está verificado.")
        : Error.Conflict("otp_already_verified", "Tu teléfono ya está verificado.");

    public static Error OtpCooldown(TimeSpan wait)
    {
        var seconds = (int)Math.Ceiling(wait.TotalSeconds);
        return Error.TooManyRequests("otp_cooldown",
            $"Esperá {seconds} segundos antes de pedir otro código.",
            new Dictionary<string, object?> { ["retryAfterSeconds"] = seconds });
    }

    public static readonly Error OtpInvalidFormat =
        Error.Validation("otp_invalid_format", "El código tiene 6 números.");

    public static readonly Error OtpExpired =
        Error.Validation("otp_expired", "El código venció o ya se usó. Pedí uno nuevo.");

    public static Error OtpInvalid(int remainingAttempts) =>
        Error.Validation("otp_invalid",
            remainingAttempts == 1
                ? "El código no es correcto. Te queda 1 intento."
                : $"El código no es correcto. Te quedan {remainingAttempts} intentos.",
            new Dictionary<string, object?> { ["remainingAttempts"] = remainingAttempts });

    public static readonly Error OtpTooManyAttempts =
        Error.TooManyRequests("otp_too_many_attempts", "Superaste los intentos para este código. Pedí uno nuevo.");

    public static Error SameContact(OtpChannel channel) => Error.Validation("same_contact", channel == OtpChannel.Email
        ? "Ese ya es tu email."
        : "Ese ya es tu celular.");

    public static readonly Error ContactCodeInvalid =
        Error.Validation("contact_code_invalid", "El código no es correcto o venció. Pedí uno nuevo.");

    public static readonly Error InvalidPaymentAlias =
        Error.Validation("invalid_payment_alias",
            "El alias tiene que tener entre 6 y 20 caracteres (letras, números, puntos o guiones), o ser un CBU/CVU de 22 números.");

    public static readonly Error ExternalLoginNotAvailable =
        new("external_login_not_available", "El ingreso con Google o Apple todavía no está disponible.", 501);

    /// <summary>Password and other Identity validation errors (already in Spanish, see SpanishIdentityErrorDescriber).</summary>
    public static Error FromIdentity(IdentityResult result) =>
        Error.Validation(
            result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal)) ? "weak_password" : "invalid_registration",
            string.Join(" ", result.Errors.Select(e => e.Description)),
            new Dictionary<string, object?> { ["errors"] = result.Errors.Select(e => e.Code).ToArray() });
}
