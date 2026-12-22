namespace FillIn.Shared.Storage;

/// <summary>
/// Tells what an uploaded file really is from its first bytes. The client's file name and Content-Type
/// are never trusted: a script renamed to .jpg is not an image.
/// </summary>
public static class ImageSniffer
{
    public sealed record ImageKind(string ContentType, string Extension);

    public static ImageKind? Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
            return new ImageKind("image/jpeg", "jpg");

        if (head.Length >= 8 && head[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return new ImageKind("image/png", "png");

        // WebP: "RIFF" <size> "WEBP"
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
            return new ImageKind("image/webp", "webp");

        return null;
    }
}
