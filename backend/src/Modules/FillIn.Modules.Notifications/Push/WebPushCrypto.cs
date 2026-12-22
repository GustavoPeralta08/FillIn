using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace FillIn.Modules.Notifications.Push;

/// <summary>
/// Web Push with the .NET crypto primitives only: payload encryption "aes128gcm" (RFC 8291 over
/// RFC 8188) and the VAPID authorization header (RFC 8292).
/// </summary>
internal static class WebPushCrypto
{
    private const int RecordSize = 4096;
    private const int KeyLength = 65; // uncompressed P-256 point: 0x04 || X || Y

    /// <summary>Encrypts <paramref name="plaintext"/> for one browser subscription.</summary>
    /// <param name="salt">16 random bytes; only tests pass their own.</param>
    /// <param name="serverKey">Ephemeral sender key; only tests pass their own.</param>
    public static byte[] Encrypt(byte[] plaintext, string p256dh, string auth, byte[]? salt = null, ECDiffieHellman? serverKey = null)
    {
        var userAgentPublic = WebEncoders.Base64UrlDecode(p256dh);
        var authSecret = WebEncoders.Base64UrlDecode(auth);
        if (userAgentPublic.Length != KeyLength || userAgentPublic[0] != 0x04 || authSecret.Length != 16)
        {
            throw new ArgumentException("Invalid push subscription keys.");
        }

        salt ??= RandomNumberGenerator.GetBytes(16);
        using var ephemeral = serverKey ?? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var serverPublic = PublicKeyBytes(ephemeral.ExportParameters(false));

        using var userAgentKey = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = userAgentPublic[1..33], Y = userAgentPublic[33..] },
        });
        var sharedSecret = ephemeral.DeriveRawSecretAgreement(userAgentKey.PublicKey);

        // RFC 8291 §3.4: IKM from the ECDH secret and the subscription's auth secret.
        var keyInfo = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), userAgentPublic, serverPublic);
        var prkKey = HKDF.Extract(HashAlgorithmName.SHA256, sharedSecret, authSecret);
        var ikm = HKDF.Expand(HashAlgorithmName.SHA256, prkKey, 32, keyInfo);

        // RFC 8188 §2.2: content key and nonce.
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var contentKey = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        // A single record: plaintext followed by the 0x02 "last record" delimiter, no padding.
        var record = Concat(plaintext, [0x02]);
        if (record.Length + 16 > RecordSize - 86) throw new ArgumentException("Push payload too large.");
        var ciphertext = new byte[record.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(contentKey, tag.Length))
        {
            aes.Encrypt(nonce, record, ciphertext, tag);
        }

        // Header: salt (16) || record size (4, big endian) || key id length (1) || key id (sender public key).
        var header = new byte[16 + 4 + 1 + KeyLength];
        salt.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), RecordSize);
        header[20] = KeyLength;
        serverPublic.CopyTo(header, 21);
        return Concat(header, ciphertext, tag);
    }

    /// <summary>"vapid t=&lt;JWT&gt;, k=&lt;public key&gt;" for a push service endpoint.</summary>
    public static string VapidAuthorization(string endpoint, WebPushOptions options, DateTimeOffset now)
    {
        var audience = new Uri(endpoint).GetLeftPart(UriPartial.Authority);
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "ES256" }));
        var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = audience,
            exp = now.AddHours(12).ToUnixTimeSeconds(),
            sub = options.Subject,
        }));

        var publicKey = WebEncoders.Base64UrlDecode(options.PublicKey);
        using var signer = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = WebEncoders.Base64UrlDecode(options.PrivateKey),
            Q = new ECPoint { X = publicKey[1..33], Y = publicKey[33..] },
        });
        // ES256 wants the raw r||s signature (IEEE P1363), which is .NET's default format.
        var signature = signer.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256);
        return $"vapid t={header}.{claims}.{Base64Url(signature)}, k={options.PublicKey}";
    }

    internal static byte[] PublicKeyBytes(ECParameters parameters) => Concat([0x04], parameters.Q.X!, parameters.Q.Y!);

    private static string Base64Url(byte[] bytes) => WebEncoders.Base64UrlEncode(bytes);

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }
}
