using System.IO.Compression;

namespace FillIn.Shared.Development;

/// <summary>
/// DEVELOPMENT ONLY. Draws a simple court picture (a vertical gradient with white court lines) as a PNG, so the sample
/// data has real photos without shipping binary files in the repo. Not an image library: just enough of the PNG format.
/// </summary>
public static class PlaceholderPng
{
    public static byte[] Court(int width, int height, (byte R, byte G, byte B) top, (byte R, byte G, byte B) bottom, bool footballLines)
    {
        var raw = new byte[height * (width * 3 + 1)];
        var marginX = width / 10;
        var marginY = height / 8;
        for (var y = 0; y < height; y++)
        {
            var row = y * (width * 3 + 1);
            raw[row] = 0;   // filter: none
            var t = (double)y / (height - 1);
            for (var x = 0; x < width; x++)
            {
                var line = IsLine(x, y, width, height, marginX, marginY, footballLines);
                var i = row + 1 + x * 3;
                raw[i] = line ? (byte)245 : Mix(top.R, bottom.R, t);
                raw[i + 1] = line ? (byte)245 : Mix(top.G, bottom.G, t);
                raw[i + 2] = line ? (byte)245 : Mix(top.B, bottom.B, t);
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)width);
        WriteBigEndian(header, 4, (uint)height);
        header[8] = 8;   // bit depth
        header[9] = 2;   // color type: RGB
        WriteChunk(png, "IHDR", header);
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            WriteChunk(png, "IDAT", compressed.ToArray());
        }

        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static bool IsLine(int x, int y, int w, int h, int mx, int my, bool football)
    {
        const int thickness = 3;
        bool Near(int value, int target) => Math.Abs(value - target) < thickness;
        var inside = x >= mx && x <= w - mx && y >= my && y <= h - my;
        if (!inside) return false;
        var border = Near(x, mx) || Near(x, w - mx) || Near(y, my) || Near(y, h - my);
        var middle = Near(x, w / 2);
        if (football)
        {
            var dx = x - w / 2;
            var dy = y - h / 2;
            var radius = h / 6;
            var circle = Math.Abs(Math.Sqrt(dx * dx + dy * dy) - radius) < thickness / 1.5;
            return border || middle || circle;
        }

        // Padel: net in the middle, service lines and the centre line between them.
        var service = Near(x, mx + (w - 2 * mx) * 3 / 10) || Near(x, w - mx - (w - 2 * mx) * 3 / 10);
        var centre = Near(y, h / 2) && x > mx + (w - 2 * mx) * 3 / 10 && x < w - mx - (w - 2 * mx) * 3 / 10;
        return border || middle || service || centre;
    }

    private static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        var length = new byte[4];
        WriteBigEndian(length, 0, (uint)data.Length);
        png.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        png.Write(typeBytes);
        png.Write(data);
        var crc = new byte[4];
        WriteBigEndian(crc, 0, Crc32(typeBytes, data));
        png.Write(crc);
    }

    private static void WriteBigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[n] = c;
        }

        return table;
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
