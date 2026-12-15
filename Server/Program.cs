using System.Net.Sockets;
using NetworkChat.Server;

var port = 5050;
if (args.Length > 1 || (args.Length == 1 && (!int.TryParse(args[0], out port) || port is < 1 or > 65535)))
{
    Console.Error.WriteLine("Укажите порт от 1 до 65535.");
    return 1;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

try
{
    var server = new TcpChatServer(port, historyPath: Path.GetFullPath("chat-history.json"));
    var running = server.RunAsync(stop.Token);
    if (!running.IsCompleted) Console.WriteLine($"Сервер слушает порт {port}. Ctrl+C для выхода.");
    await running;
    return 0;
}
catch (Exception e) when (e is SocketException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"Не удалось запустить сервер: {e.Message}");
    return 1;
}
