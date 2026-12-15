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
    await CheckSavedHistory();
    Console.WriteLine("Проверки TCP-чата прошли.");
}
finally
{
    stop.Cancel();
    await serverTask.WaitAsync(token);
}

async Task CheckSavedHistory()
{
    var historyFile = Path.Combine(Path.GetTempPath(), $"messenger-max-test-{Guid.NewGuid():N}.json");
    try
    {
        Guid keptId;
        using (var shutdown = new CancellationTokenSource())
        {
            var instance = new TcpChatServer(0, ip, historyFile);
            var running = instance.RunAsync(shutdown.Token);
            try
            {
                using var owner = await ChatConnection.ConnectAsync(ip, instance.Port, "Автор", token);
                using var other = await ChatConnection.ConnectAsync(ip, instance.Port, "Читатель", token);
                await owner.SendAsync("Первый текст", token);
                var first = await Expect(owner, PacketType.Chat);
                keptId = first.MessageId ?? throw new Exception("Нет ID сообщения.");
                Check((await Expect(other, PacketType.Chat)).MessageId == keptId, "Клиенты получили разные ID.");

                await other.EditAsync(keptId, "Чужая правка", token);
                Check((await Expect(other, PacketType.Error)).Text?.Contains("только свои") == true, "Разрешена чужая правка.");
                await other.DeleteAsync(keptId, token);
                Check((await Expect(other, PacketType.Error)).Text?.Contains("только свои") == true, "Разрешено чужое удаление.");

                await owner.EditAsync(keptId, "Исправленный текст", token);
                foreach (var client in new[] { owner, other })
                    Check(await Expect(client, PacketType.Edit) is { Text: "Исправленный текст" } edit &&
                        edit.MessageId == keptId, "Правка не дошла до обоих клиентов.");

                await owner.SendAsync("Удаляемый текст", token);
                var removedId = (await Expect(owner, PacketType.Chat)).MessageId!.Value;
                await Expect(other, PacketType.Chat);
                await owner.DeleteAsync(removedId, token);
                foreach (var client in new[] { owner, other })
                    Check((await Expect(client, PacketType.Delete)).MessageId == removedId, "Удаление не дошло до обоих клиентов.");

                using var newcomer = await ChatConnection.ConnectAsync(ip, instance.Port, "Новый", token);
                Check((await Expect(newcomer, PacketType.History)).Text == "Исправленный текст",
                    "Новое подключение не получило изменённый текст.");
                Check((await newcomer.ReadAsync(token))?.Type == PacketType.Notice, "В истории осталось удалённое сообщение.");

                owner.Dispose();
                while ((await Expect(other, PacketType.Roster)).Users?.Contains("Автор") == true) { }
                using var sameName = await ChatConnection.ConnectAsync(ip, instance.Port, "Автор", token);
                await sameName.DeleteAsync(keptId, token);
                Check((await Expect(sameName, PacketType.Error)).Text?.Contains("текущего подключения") == true,
                    "Повторный вход разрешил удалить старое сообщение.");
            }
            finally
            {
                shutdown.Cancel();
                await running.WaitAsync(token);
            }
        }

        using var stopAgain = new CancellationTokenSource();
        var restarted = new TcpChatServer(0, ip, historyFile);
        var restartedTask = restarted.RunAsync(stopAgain.Token);
        try
        {
            using var reader = await ChatConnection.ConnectAsync(ip, restarted.Port, "Автор", token);
            var saved = await Expect(reader, PacketType.History);
            Check(saved.MessageId == keptId && saved.Text == "Исправленный текст", "История потерялась при перезапуске.");
            Check((await reader.ReadAsync(token))?.Type == PacketType.Notice, "Удалённое сообщение вернулось после перезапуска.");
            await reader.EditAsync(keptId, "Старая правка", token);
            Check((await Expect(reader, PacketType.Error)).Text?.Contains("текущего подключения") == true,
                "Сообщение из прошлой сессии получилось изменить.");
        }
        finally
        {
            stopAgain.Cancel();
            await restartedTask.WaitAsync(token);
        }
    }
    finally
    {
        File.Delete(historyFile);
        File.Delete(historyFile + ".tmp");
    }
}
