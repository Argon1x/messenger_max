using System.Text.Json;
using NetworkChat.ChatCore;

namespace NetworkChat.Server;

internal sealed class ChatHistory(string? path)
{
    public IReadOnlyList<Packet> Messages { get; private set; } =
        path is not null && File.Exists(path)
            ? JsonSerializer.Deserialize<List<Packet>>(File.ReadAllText(path)) ?? []
            : [];

    public void Save(List<Packet> messages)
    {
        if (path is not null)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(messages));
            File.Move(temporary, path, overwrite: true);
        }
        Messages = messages;
    }
}
