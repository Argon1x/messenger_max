using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using NetworkChat.ChatCore;

namespace NetworkChat.Server;

public sealed class ClientSession(TcpClient socket, ChatRoom room) : IParticipant
{
    private readonly Channel<Packet> outgoing = Channel.CreateBounded<Packet>(256);
    public string Name { get; private set; } = "";

    public void Send(Packet packet)
    {
        if (!outgoing.Writer.TryWrite(packet)) socket.Dispose();
    }

    public async Task RunAsync(CancellationToken serverToken)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
        var token = lifetime.Token;
        Task? sender = null;
        using (socket)
        {
            try
            {
                using var packets = new PacketStream(socket.GetStream());
                using var handshake = CancellationTokenSource.CreateLinkedTokenSource(token);
                handshake.CancelAfter(TimeSpan.FromSeconds(15));
                var first = await packets.ReadAsync(handshake.Token);
                if (first is null) return;
                Name = first.Name?.Trim() ?? "";
                string? error = first.Type != PacketType.Join || Name.Length is 0 or > 32 ||
                    Name.Any(char.IsControl) ? "Введите имя от 1 до 32 символов." : null;
                if (error is null && !room.TryJoin(this)) error = "Это имя уже занято.";
                if (error is not null)
                {
                    await packets.WriteAsync(new Packet(PacketType.Error, Text: error), token);
                    return;
                }

                sender = SendAsync(packets, lifetime);
                try
                {
                    while (await packets.ReadAsync(token) is { } packet)
                        if (packet.Type == PacketType.Chat) room.Say(this, packet.Text);
                }
                finally
                {
                    room.Leave(this);
                    outgoing.Writer.TryComplete();
                    lifetime.Cancel();
                    await sender;
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or
                OperationCanceledException or ObjectDisposedException or JsonException or
                InvalidDataException or DecoderFallbackException)
            {
            }
            finally
            {
                if (sender is null) room.Leave(this);
            }
        }
    }

    private async Task SendAsync(PacketStream packets, CancellationTokenSource lifetime)
    {
        try
        {
            await foreach (var packet in outgoing.Reader.ReadAllAsync(lifetime.Token))
                await packets.WriteAsync(packet, lifetime.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or
            OperationCanceledException or ObjectDisposedException)
        {
            lifetime.Cancel();
        }
    }
}
