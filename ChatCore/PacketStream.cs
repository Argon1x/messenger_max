using System.Text;
using System.Text.Json;

namespace NetworkChat.ChatCore;

public sealed class PacketStream : IDisposable
{
    private readonly Stream stream;
    private readonly StreamReader reader;

    public PacketStream(Stream stream)
    {
        this.stream = stream;
        reader = new StreamReader(stream, new UTF8Encoding(false, true), leaveOpen: true);
    }

    public async Task<Packet?> ReadAsync(CancellationToken token)
    {
        var line = await reader.ReadLineAsync(token);
        if (line is null) return null;
        if (line.Length > 16384) throw new InvalidDataException("Слишком длинный пакет.");
        var packet = JsonSerializer.Deserialize<Packet>(line);
        if (string.IsNullOrEmpty(packet?.Type))
            throw new InvalidDataException("Неверный пакет.");
        return packet;
    }

    public Task WriteAsync(Packet packet, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(packet) + "\n");
        return stream.WriteAsync(bytes.AsMemory(), token).AsTask();
    }

    public void Dispose() => reader.Dispose();
}
