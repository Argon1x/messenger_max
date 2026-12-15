using System.Net;
using System.Net.Sockets;
using NetworkChat.ChatCore;

namespace NetworkChat.ChatCore;

public sealed class ChatConnection : IDisposable
{
    private readonly TcpClient socket;
    private readonly PacketStream packets;

    public bool SupportsImages { get; private set; }

    private ChatConnection(TcpClient socket)
    {
        this.socket = socket;
        packets = new PacketStream(socket.GetStream());
    }

    public static async Task<ChatConnection> ConnectAsync(IPAddress ip, int port, string name,
        CancellationToken token)
    {
        var socket = new TcpClient(ip.AddressFamily);
        ChatConnection? connection = null;
        try
        {
            await socket.ConnectAsync(ip, port, token);
            connection = new ChatConnection(socket);
            await connection.packets.WriteAsync(new Packet(PacketType.Join, Name: name), token);
            var reply = await connection.ReadAsync(token);
            if (reply?.Type != PacketType.Welcome)
                throw new InvalidDataException(reply?.Text ?? "Сервер не подтвердил подключение.");
            connection.SupportsImages = reply.SupportsImages;
            return connection;
        }
        catch
        {
            try { connection?.Dispose(); }
            finally { socket.Dispose(); }
            throw;
        }
    }

    public Task SendAsync(string text, CancellationToken token) =>
        packets.WriteAsync(new Packet(PacketType.Chat, Text: text), token);

    public Task SendImageAsync(string name, byte[] image, CancellationToken token) =>
        SupportsImages
            ? packets.WriteAsync(new Packet(PacketType.Image, Image: image, FileName: name), token)
            : Task.FromException(new InvalidDataException("Сервер не поддерживает фото. Перезапусти его из обновлённого проекта."));

    public Task EditAsync(Guid id, string text, CancellationToken token) =>
        packets.WriteAsync(new Packet(PacketType.Edit, Text: text, MessageId: id), token);

    public Task DeleteAsync(Guid id, CancellationToken token) =>
        packets.WriteAsync(new Packet(PacketType.Delete, MessageId: id), token);

    public Task<Packet?> ReadAsync(CancellationToken token) => packets.ReadAsync(token);

    public void Dispose()
    {
        try { packets.Dispose(); }
        finally { socket.Dispose(); }
    }
}
