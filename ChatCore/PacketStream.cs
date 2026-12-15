using System.Text.Json;

namespace NetworkChat.ChatCore;

public sealed class PacketStream(Stream stream) : IDisposable
{
    private const int TextLimit = 16384;
    private const int PacketLimit = 8 * 1024 * 1024;
    private readonly byte[] buffer = new byte[8192];
    private int start;
    private int end;

    public async Task<Packet?> ReadAsync(CancellationToken token)
    {
        using var line = new MemoryStream();
        while (true)
        {
            if (start == end)
            {
                end = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
                start = 0;
                if (end == 0) return line.Length == 0 ? null : Parse(line);
            }

            var newline = Array.IndexOf(buffer, (byte)'\n', start, end - start);
            var length = (newline < 0 ? end : newline) - start;
            if (line.Length + length > PacketLimit)
                throw new InvalidDataException("Слишком длинный пакет.");
            line.Write(buffer, start, length);
            start = newline < 0 ? end : newline + 1;
            if (newline >= 0) return Parse(line);
        }
    }

    private static Packet Parse(MemoryStream line)
    {
        var packet = JsonSerializer.Deserialize<Packet>(line.GetBuffer().AsSpan(0, (int)line.Length));
        if (string.IsNullOrEmpty(packet?.Type))
            throw new InvalidDataException("Неверный пакет.");
        if (line.Length > TextLimit && packet.Type is not (PacketType.Image or PacketType.History))
            throw new InvalidDataException("Слишком длинный текстовый пакет.");
        return packet;
    }

    public async Task WriteAsync(Packet packet, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(packet);
        if (bytes.Length > PacketLimit) throw new InvalidDataException("Слишком длинный пакет.");
        await stream.WriteAsync(bytes, token).ConfigureAwait(false);
        await stream.WriteAsync("\n"u8.ToArray(), token).ConfigureAwait(false);
    }

    public void Dispose() { }
}
