using System.Net;
using System.Net.Sockets;

namespace NetworkChat.Server;

public sealed class TcpChatServer(int port, IPAddress? address = null, string? historyPath = null)
{
    private readonly TcpListener listener = new(address ?? IPAddress.Any, port);
    private readonly ChatRoom room = new(historyPath);

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    public async Task RunAsync(CancellationToken token)
    {
        var clients = new List<Task>();
        listener.Start();
        try
        {
            while (!token.IsCancellationRequested)
            {
                var socket = await listener.AcceptTcpClientAsync(token);
                clients.RemoveAll(task => task.IsCompletedSuccessfully);
                clients.Add(new ClientSession(socket, room).RunAsync(token));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
            await Task.WhenAll(clients);
        }
    }
}
