using System.Net;
using System.Net.Sockets;
using NetworkChat.Server;
using NetworkChat.ChatCore;

using var stop = new CancellationTokenSource();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
var token = timeout.Token;
var server = new TcpChatServer(0, IPAddress.Loopback);
var serverTask = server.RunAsync(stop.Token);
var ip = IPAddress.Loopback;
var port = server.Port;

async Task<Packet> Expect(ChatConnection client, string type)
{
    while (await client.ReadAsync(token) is { } packet)
        if (packet.Type == type) return packet;
    throw new Exception($"Соединение закрыто: ожидали {type}.");
}

void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

try
{
    using var alice = await ChatConnection.ConnectAsync(ip, port, "Алиса", token);
    Check((await Expect(alice, PacketType.Notice)).Text?.Contains("вошёл") == true, "Нет уведомления о входе");
    Check((await Expect(alice, PacketType.Roster)).Users?.SequenceEqual(["Алиса"]) == true, "Неверный список после входа");

    using (var bob = await ChatConnection.ConnectAsync(ip, port, "Борис", token))
    {
        Check((await Expect(alice, PacketType.Notice)).Text?.Contains("Борис") == true, "Первый клиент не увидел второго");
        Check((await Expect(alice, PacketType.Roster)).Users?.Length == 2, "Список первого клиента не обновился");
        Check((await Expect(bob, PacketType.Roster)).Users?.Length == 2, "Новый клиент не получил список");

        await alice.SendAsync("Привет!", token);
        foreach (var client in new[] { alice, bob })
        {
            var packet = await Expect(client, PacketType.Chat);
            Check(packet is { Name: "Алиса", Text: "Привет!", Time: not null }, "Потеряны имя, время или текст");
            Check((DateTimeOffset.UtcNow - packet.Time!.Value).Duration() < TimeSpan.FromSeconds(10), "Неверное серверное время");
        }
    }

    Check((await Expect(alice, PacketType.Notice)).Text?.Contains("вышел") == true, "Нет уведомления о выходе");
    Check((await Expect(alice, PacketType.Roster)).Users?.SequenceEqual(["Алиса"]) == true, "Вышедший остался в списке");

    async Task RejectName(string name, string expected)
    {
        try
        {
            using var invalid = await ChatConnection.ConnectAsync(ip, port, name, token);
            throw new Exception("Сервер принял недопустимое имя.");
        }
        catch (InvalidDataException e)
        {
            Check(e.Message.Contains(expected), "Неожиданная причина отказа.");
        }
    }

    await RejectName("   ", "Введите имя");
    await RejectName(" алиса ", "занято");

    using var abrupt = new TcpClient();
    await abrupt.ConnectAsync(ip, port, token);
    using var raw = new StreamWriter(abrupt.GetStream(), leaveOpen: true) { AutoFlush = true };
    await raw.WriteLineAsync("{not json}".AsMemory(), token);
    await alice.SendAsync("Сервер ещё работает", token);
    Check((await Expect(alice, PacketType.Chat)).Text == "Сервер ещё работает", "Сбой одного клиента задел остальных.");

    using (var disconnected = new TcpClient())
    {
        await disconnected.ConnectAsync(ip, port, token);
        using var wire = new PacketStream(disconnected.GetStream());
        await wire.WriteAsync(new Packet(PacketType.Join, Name: "Вера"), token);
        Check((await wire.ReadAsync(token))?.Type == PacketType.Welcome, "Сервер не принял новое подключение.");
        Check((await Expect(alice, PacketType.Roster)).Users?.Contains("Вера") == true, "Новая участница не появилась.");
    }

    Check((await Expect(alice, PacketType.Notice)).Text?.Contains("Вера вышел") == true, "Резкий разрыв не замечен.");
    Check((await Expect(alice, PacketType.Roster)).Users?.SequenceEqual(["Алиса"]) == true, "После разрыва список устарел.");

    using (var returned = await ChatConnection.ConnectAsync(ip, port, "Борис", token))
    {
        Check((await Expect(returned, PacketType.Notice)).Text?.Contains("Борис вошёл") == true,
            "Имя не освободилось после отключения.");
        Check((await Expect(alice, PacketType.Roster)).Users?.Contains("Борис") == true,
            "После повторного подключения список не обновился.");
    }
    await Expect(alice, PacketType.Roster);

    stop.Cancel();
    await serverTask.WaitAsync(token);
    Check(await alice.ReadAsync(token) is null, "Остановка сервера не закрыла открытое соединение.");
    try
    {
        using var unavailable = await ChatConnection.ConnectAsync(ip, port, "Дима", token);
        throw new Exception("После остановки сервер всё ещё принимает подключения.");
    }
    catch (SocketException) { }
    Console.WriteLine("Проверки TCP-чата прошли.");
}
finally
{
    stop.Cancel();
    await serverTask.WaitAsync(token);
}
