using NetworkChat.ChatCore;

namespace NetworkChat.Server;

public interface IParticipant
{
    string Name { get; }
    void Send(Packet packet);
    void SendBatch(IReadOnlyList<Packet> packets);
}

public sealed class ChatRoom
{
    private readonly object gate = new();
    private readonly Dictionary<string, IParticipant> users = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<Guid, IParticipant> authors = new();
    private readonly ChatHistory history;

    public ChatRoom(string? historyPath = null) => history = new ChatHistory(historyPath);

    public bool TryJoin(IParticipant person)
    {
        lock (gate)
        {
            if (!users.TryAdd(person.Name, person)) return false;
            person.Send(new Packet(PacketType.Welcome, SupportsImages: true));
            person.SendBatch(history.Messages.Select(message => message with { Type = PacketType.History }).ToArray());
            Broadcast(new Packet(PacketType.Notice, Text: $"{person.Name} вошёл в чат.",
                Time: DateTimeOffset.UtcNow));
            SendRoster();
            return true;
        }
    }

    public void Say(IParticipant person, string? text)
    {
        text = ValidateText(person, text);
        if (text is null) return;
        lock (gate)
        {
            var id = Guid.NewGuid();
            var message = new Packet(PacketType.Chat, Name: person.Name, Text: text,
                Time: DateTimeOffset.UtcNow, MessageId: id);
            if (!Save(person, [.. history.Messages, message])) return;
            authors[id] = person;
            Broadcast(message);
        }
    }

    public void SendImage(IParticipant person, Packet packet)
    {
        var name = ChatImage.VerifiedName(packet.FileName, packet.Image);
        if (name is null)
        {
            person.Send(new Packet(PacketType.Error, Text: ChatImage.Error));
            return;
        }

        lock (gate)
        {
            var id = Guid.NewGuid();
            var message = new Packet(PacketType.Image, Name: person.Name, Time: DateTimeOffset.UtcNow,
                MessageId: id, Image: packet.Image, FileName: name);
            if (!Save(person, [.. history.Messages, message])) return;
            authors[id] = person;
            Broadcast(message);
        }
    }

    public void Change(IParticipant person, Guid? messageId, string? text, bool delete)
    {
        lock (gate)
        {
            if (messageId is not { } id || !authors.TryGetValue(id, out var author) ||
                !ReferenceEquals(author, person))
            {
                person.Send(new Packet(PacketType.Error, Text: "Можно менять только свои сообщения текущего подключения."));
                return;
            }

            var updated = history.Messages.ToList();
            var index = updated.FindIndex(message => message.MessageId == id);
            if (index < 0) return;
            if (delete) updated.RemoveAt(index);
            else
            {
                if (updated[index].Image is not null)
                {
                    person.Send(new Packet(PacketType.Error, Text: "Изображение можно удалить, но нельзя редактировать."));
                    return;
                }
                text = ValidateText(person, text);
                if (text is null) return;
                updated[index] = updated[index] with { Text = text };
            }

            if (!Save(person, updated)) return;
            if (delete) authors.Remove(id);
            Broadcast(new Packet(delete ? PacketType.Delete : PacketType.Edit, Text: text, MessageId: id));
        }
    }

    private static string? ValidateText(IParticipant person, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (text.Length <= 2000) return text;
        person.Send(new Packet(PacketType.Error, Text: "До 2000 символов в сообщении."));
        return null;
    }

    private bool Save(IParticipant person, List<Packet> updated)
    {
        try
        {
            history.Save(updated);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            person.Send(new Packet(PacketType.Error, Text: "Не удалось сохранить историю на сервере."));
            return false;
        }
    }

    public void Leave(IParticipant person)
    {
        lock (gate)
        {
            if (!users.TryGetValue(person.Name, out var current) || !ReferenceEquals(current, person))
                return;
            users.Remove(person.Name);
            foreach (var id in authors.Where(pair => ReferenceEquals(pair.Value, person)).Select(pair => pair.Key).ToArray())
                authors.Remove(id);
            Broadcast(new Packet(PacketType.Notice, Text: $"{person.Name} вышел из чата.",
                Time: DateTimeOffset.UtcNow));
            SendRoster();
        }
    }

    private void SendRoster()
    {
        var names = users.Values.Select(person => person.Name)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        Broadcast(new Packet(PacketType.Roster, Users: names));
    }

    private void Broadcast(Packet packet)
    {
        foreach (var person in users.Values) person.Send(packet);
    }
}
