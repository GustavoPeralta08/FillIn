using FillIn.Shared.Email;
using static FillIn.Shared.Email.EmailLayout;

namespace FillIn.Modules.Identity.Application.Emails;

/// <summary>The account emails: verification code, new-email code and password reset.</summary>
internal static class IdentityEmails
{
    public static EmailMessage VerificationCode(string to, string code, int minutes)
    {
        const string title = "Verificá tu email";
        var html = Wrap(title, $"Tu código de verificación es {code}",
            Paragraph("¡Hola! Para terminar de crear tu cuenta en FillIn, ingresá este código en la app:")
            + Code(code)
            + Note($"El código vence en {minutes} minutos y sirve una sola vez. No se lo pases a nadie: FillIn nunca te lo va a pedir.")
            + Note("Si no creaste una cuenta en FillIn, ignorá este email."));
        var text = $"""
            Verificá tu email

            Para terminar de crear tu cuenta en FillIn, ingresá este código en la app:

                {code}

            El código vence en {minutes} minutos y sirve una sola vez. No se lo pases a nadie.
            Si no creaste una cuenta en FillIn, ignorá este email.
            """;
        return new EmailMessage(to, $"{code} es tu código de verificación de FillIn", html, text);
    }

    public static EmailMessage EmailChangeCode(string to, string code)
    {
        const string title = "Confirmá tu nuevo email";
        var html = Wrap(title, $"Tu código es {code}",
            Paragraph("Pediste usar esta dirección en tu cuenta de FillIn. Ingresá este código en la app para confirmarla:")
            + Code(code)
            + Note("Si no pediste cambiar tu email, ignorá este mensaje: tu cuenta sigue igual."));
        var text = $"""
            Confirmá tu nuevo email

            Ingresá este código en la app de FillIn para confirmar esta dirección:

                {code}

            Si no pediste cambiar tu email, ignorá este mensaje.
            """;
        return new EmailMessage(to, $"{code} es tu código para confirmar tu email en FillIn", html, text);
    }

    public static EmailMessage PasswordReset(string to, string link, int minutes)
    {
        const string title = "Elegí una contraseña nueva";
        var html = Wrap(title, "Restablecé tu contraseña de FillIn",
            Paragraph("Recibimos un pedido para restablecer la contraseña de tu cuenta de FillIn. Tocá el botón para elegir una nueva:")
            + Button("Elegir contraseña nueva", link)
            + Note($"El enlace vence en {Duration(minutes)} y sirve una sola vez. Al cambiarla, se cierran las sesiones abiertas.")
            + Note("Si no lo pediste, ignorá este email: tu contraseña no cambia."));
        var text = $"""
            Elegí una contraseña nueva

            Recibimos un pedido para restablecer la contraseña de tu cuenta de FillIn.
            Entrá a este enlace para elegir una nueva:

            {link}

            El enlace vence en {Duration(minutes)} y sirve una sola vez.
            Si no lo pediste, ignorá este email: tu contraseña no cambia.
            """;
        return new EmailMessage(to, "Restablecé tu contraseña de FillIn", html, text);
    }

    private static string Duration(int minutes)
        => minutes % 60 == 0 ? (minutes == 60 ? "1 hora" : $"{minutes / 60} horas") : $"{minutes} minutos";
}
