using System.Collections.ObjectModel;
using NetworkChat.ChatCore;
using Avalonia.Media.Imaging;

namespace NetworkChat.Client;

public sealed record MessageRow(Guid? Id, string? Text, string Prefix, bool CanChange, byte[]? Image = null, string? FileName = null, Bitmap? Preview = null)
{
    public string Label => Prefix + (FileName ?? Text);
    public bool HasPreview => Preview is not null;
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
        ClearMessages();
        users.Clear();
        InputBox.Clear();
        FinishEdit();
    }

    private void ClearMessages()
    {
        foreach (var row in messages) row.Preview?.Dispose();
        messages.Clear();
    }

    private void StartEdit()
    {
        if (SelectedOwnMessage is not { Id: { } id, Image: null } row) return;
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

    private void SetMessageActions()
    {
        var selected = SelectedOwnMessage;
        DeleteButton.IsEnabled = connection is not null && selected is not null;
        EditButton.IsEnabled = connection is not null && selected is { Image: null };
        AttachImageButton.IsEnabled = connection is not null;
        SaveImageButton.IsEnabled = MessagesList.SelectedItem is MessageRow { Image: not null };
    }

    private void ClearUsers() => users.Clear();

    private async Task ShowPacketAsync(Packet packet, CancellationToken token)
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
                if (packet.Type == PacketType.Delete)
                {
                    var removed = messages[i];
                    messages.RemoveAt(i);
                    removed.Preview?.Dispose();
                }
                else messages[i] = messages[i] with { Text = packet.Text };
                break;
            }
            SetMessageActions();
            return;
        }

        string? fileName = null;
        Bitmap? preview = null;
        if (packet.Image is { } image && packet.Type is PacketType.Image or PacketType.History)
        {
            fileName = ChatImage.VerifiedName(packet.FileName, image);
            if (fileName is null) return;
            preview = await Task.Run(() => DecodePreview(image), token);
            if (token.IsCancellationRequested)
            {
                preview?.Dispose();
                return;
            }
        }

        var time = packet.Time?.ToLocalTime().ToString("HH:mm:ss");
        var row = packet.Type switch
        {
            PacketType.Chat or PacketType.History or PacketType.Image => new MessageRow(packet.MessageId, packet.Text,
                $"[{time}] {packet.Name}: ", packet.Type != PacketType.History && packet.MessageId is not null &&
                string.Equals(packet.Name, currentName, StringComparison.OrdinalIgnoreCase), packet.Image, fileName, preview),
            PacketType.Notice => new MessageRow(null, packet.Text, $"[{time}] ", false),
            PacketType.Error => new MessageRow(null, packet.Text, "", false),
            _ => null
        };
        if (row is null) return;
        messages.Add(row);
        if (packet.Type != PacketType.History) MessagesList.ScrollIntoView(messages.Count - 1);
    }
}
