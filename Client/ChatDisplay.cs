using System.Collections.ObjectModel;
using NetworkChat.ChatCore;

namespace NetworkChat.Client;

public sealed record MessageRow(Guid? Id, string? Text, string Prefix, bool CanChange)
{
    public string Label => Prefix + Text;
}

public sealed partial class MainWindow
{
    private readonly ObservableCollection<MessageRow> messages = new();
    private readonly ObservableCollection<string> users = new();

    private MessageRow? SelectedOwnMessage =>
        MessagesList.SelectedItem is MessageRow { CanChange: true } row ? row : null;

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
        FinishEdit();
    }

    private void StartEdit()
    {
        if (SelectedOwnMessage is not { Id: { } id } row) return;
        editingId = id;
        InputBox.Text = row.Text;
        SendButton.Content = "Сохранить";
        InputBox.Focus();
        InputBox.SelectAll();
    }

    private void FinishEdit()
    {
        editingId = null;
        SendButton.Content = "Отправить";
    }

    private void SetMessageActions() =>
        EditButton.IsEnabled = DeleteButton.IsEnabled = connection is not null && SelectedOwnMessage is not null;

    private void ClearUsers() => users.Clear();

    private void ShowPacket(Packet packet)
    {
        if (packet.Type == PacketType.Roster)
        {
            users.Clear();
            foreach (var name in packet.Users ?? []) users.Add(name);
            return;
        }

        if (packet.Type is PacketType.Edit or PacketType.Delete)
        {
            if (packet.MessageId is not { } id) return;
            for (var i = 0; i < messages.Count; i++)
            {
                if (messages[i].Id != id) continue;
                if (packet.Type == PacketType.Delete) messages.RemoveAt(i);
                else messages[i] = messages[i] with { Text = packet.Text };
                break;
            }
            SetMessageActions();
            return;
        }

        var time = packet.Time?.ToLocalTime().ToString("HH:mm:ss");
        var row = packet.Type switch
        {
            PacketType.Chat or PacketType.History => new MessageRow(packet.MessageId, packet.Text,
                $"[{time}] {packet.Name}: ", packet.Type == PacketType.Chat && packet.MessageId is not null &&
                string.Equals(packet.Name, currentName, StringComparison.OrdinalIgnoreCase)),
            PacketType.Notice => new MessageRow(null, packet.Text, $"[{time}] ", false),
            PacketType.Error => new MessageRow(null, packet.Text, "", false),
            _ => null
        };
        if (row is null) return;
        messages.Add(row);
        if (packet.Type != PacketType.History) MessagesList.ScrollIntoView(messages.Count - 1);
    }
}
