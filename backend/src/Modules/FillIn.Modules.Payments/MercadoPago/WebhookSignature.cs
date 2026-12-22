using System.Security.Cryptography;
using System.Text;

namespace FillIn.Modules.Payments.MercadoPago;

/// <summary>
/// Verifies Mercado Pago's x-signature header ("ts=…,v1=…"): v1 must be the HMAC-SHA256, keyed with
/// the application's secret signature, of "id:{data.id};request-id:{x-request-id};ts:{ts};"
/// (data.id in lower case when it is alphanumeric).
/// </summary>
internal static class WebhookSignature
{
    public static bool IsValid(string? signatureHeader, string? requestId, string? dataId, string secret)
    {
        if (string.IsNullOrEmpty(signatureHeader) || string.IsNullOrEmpty(requestId)
            || string.IsNullOrEmpty(dataId) || string.IsNullOrEmpty(secret))
        {
            return false;
        }

        string? ts = null, v1 = null;
        foreach (var part in signatureHeader.Split(','))
        {
            var pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) continue;
            if (pair[0] == "ts") ts = pair[1];
            else if (pair[0] == "v1") v1 = pair[1];
        }

        if (ts is null || v1 is null || v1.Length != 64 || !v1.All(char.IsAsciiHexDigit))
        {
            return false;
        }

        var expected = Compute(secret, dataId, requestId, ts);
        return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(v1));
    }

    /// <summary>The v1 value for these inputs (lower-case hex).</summary>
    public static string Compute(string secret, string dataId, string requestId, string ts)
    {
        var id = dataId.All(char.IsAsciiLetterOrDigit) ? dataId.ToLowerInvariant() : dataId;
        var manifest = $"id:{id};request-id:{requestId};ts:{ts};";
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest)));
    }
}
