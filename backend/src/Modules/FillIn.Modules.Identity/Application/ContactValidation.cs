using System.Diagnostics.CodeAnalysis;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace FillIn.Modules.Identity.Application;

internal static partial class ContactValidation
{
    /// <summary>
    /// Accepts international E.164 numbers ("+5493511234567"), ignoring spaces, dashes and
    /// parentheses. The app sends numbers already in this format.
    /// </summary>
    public static bool TryNormalizePhone(string? input, [NotNullWhen(true)] out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var compact = new string(input.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '(' or ')')).ToArray());
        if (!E164().IsMatch(compact))
        {
            return false;
        }

        normalized = compact;
        return true;
    }

    public static bool IsValidEmail(string email)
        => email.Length <= 256
           && MailAddress.TryCreate(email, out var address)
           && address.Address == email;

    /// <summary>Mercado Pago alias (6–20 letters, digits, dots, dashes) or a 22-digit CBU/CVU.</summary>
    public static bool IsValidPaymentAlias(string alias)
        => MercadoPagoAlias().IsMatch(alias) || CbuOrCvu().IsMatch(alias);

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164();

    [GeneratedRegex(@"^[a-zA-Z0-9.\-]{6,20}$")]
    private static partial Regex MercadoPagoAlias();

    [GeneratedRegex(@"^\d{22}$")]
    private static partial Regex CbuOrCvu();
}
