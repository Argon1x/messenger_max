using System.Buffers.Binary;

namespace NetworkChat.ChatCore;

public static class ChatImage
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const string Error = "Выбери PNG, JPG или JPEG до 5 МБ.";

    public static string? VerifiedName(string? name, byte[]? data)
    {
        if (string.IsNullOrWhiteSpace(name) || data is not { Length: > 0 and <= MaxBytes }) return null;
        name = Path.GetFileName(name.Replace('\\', '/'));
        if (name.Length > 120 || name.Any(char.IsControl)) return null;
        var extension = Path.GetExtension(name).ToLowerInvariant();
        ReadOnlySpan<byte> bytes = data;
        return extension switch
        {
            ".png" when IsPng(bytes) => name,
            ".jpg" or ".jpeg" when IsJpeg(bytes) => name,
            _ => null
        };
    }

    public static async Task<byte[]> ReadAsync(Stream source, CancellationToken token)
    {
        using var image = new MemoryStream();
        var buffer = new byte[32768];
        while (true)
        {
            var count = await source.ReadAsync(buffer, token).ConfigureAwait(false);
            if (count == 0) return image.ToArray();
            if (image.Length + count > MaxBytes) throw new InvalidDataException(Error);
            image.Write(buffer, 0, count);
        }
    }

    private static bool IsPng(ReadOnlySpan<byte> data) =>
        data.Length >= 33 && data.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
        data.Slice(12, 4).SequenceEqual("IHDR"u8) &&
        ValidSize(BinaryPrimitives.ReadUInt32BigEndian(data[16..]), BinaryPrimitives.ReadUInt32BigEndian(data[20..]));

    private static bool IsJpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 255 || data[1] != 216) return false;
        int offset = 2;
        while (offset + 3 < data.Length && data[offset++] == 255)
        {
            while (offset < data.Length && data[offset] == 255) offset++;
            if (offset >= data.Length) return false;
            var marker = data[offset++];
            if (marker is 0xd9 or 0xda || offset + 2 > data.Length) return false;
            if (marker is 0x01 or >= 0xd0 and <= 0xd7) continue;
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
            if (length < 2 || length > data.Length - offset) return false;
            if (marker is 0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf)
                return length >= 8 && ValidSize(BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 5)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 3)..]));
            offset += length;
        }
        return false;
    }

    private static bool ValidSize(uint width, uint height) =>
        width is > 0 and <= 16384 && height is > 0 and <= 16384 && (ulong)width * height <= 50_000_000;
}
