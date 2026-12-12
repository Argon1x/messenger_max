using NetworkChat.ChatCore;

namespace NetworkChat.Server;

public interface IParticipant
{
    string Name { get; }
    void Send(Packet packet);
}

public sealed class ChatRoom
{
    private readonly object gate = new();
    private readonly Dictionary<string, IParticipant> users = new(StringComparer.OrdinalIgnoreCase);

    public bool TryJoin(IParticipant person)
    {
        lock (gate)
        {
            if (!users.TryAdd(person.Name, person)) return false;
            person.Send(new Packet(PacketType.Welcome));
            Broadcast(new Packet(PacketType.Notice, Text: $"{person.Name} вошёл в чат.",
                Time: DateTimeOffset.UtcNow));
            SendRoster();
            return true;
        }
    }

    public void Say(IParticipant person, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text.Length > 2000)
        {
            person.Send(new Packet(PacketType.Error, Text: "До 2000 символов в сообщении."));
            return;
        }

        lock (gate)
            Broadcast(new Packet(PacketType.Chat, Name: person.Name, Text: text.Trim(),
                Time: DateTimeOffset.UtcNow));
    }

    public void Leave(IParticipant person)
    {
        lock (gate)
        {
            if (!users.TryGetValue(person.Name, out var current) || !ReferenceEquals(current, person))
                return;
            users.Remove(person.Name);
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
