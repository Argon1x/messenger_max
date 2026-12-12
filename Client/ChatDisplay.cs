using System.Collections.ObjectModel;
using NetworkChat.ChatCore;

namespace NetworkChat.Client;

public sealed partial class MainWindow
{
    private readonly ObservableCollection<string> messages = new();
    private readonly ObservableCollection<string> users = new();

    private void InitDisplay()
    {
        MessagesList.ItemsSource = messages;
        UsersList.ItemsSource = users;
    }

    private void ClearSession()
    {
        messages.Clear();
        users.Clear();
        InputBox.Clear();
    }

    private void ClearUsers() => users.Clear();

    private void ShowPacket(Packet packet)
    {
        if (packet.Type == PacketType.Roster)
        {
            users.Clear();
            foreach (var name in packet.Users ?? []) users.Add(name);
            return;
        }

        var time = packet.Time?.ToLocalTime().ToString("HH:mm:ss");
        var line = packet.Type switch
        {
            PacketType.Chat => $"[{time}] {packet.Name}: {packet.Text}",
            PacketType.Notice => $"[{time}] {packet.Text}",
            PacketType.Error => packet.Text,
            _ => null
        };
        if (line is null) return;
        messages.Add(line);
        MessagesList.ScrollIntoView(messages.Count - 1);
    }
}
