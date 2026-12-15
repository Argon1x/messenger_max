using System.Net.Sockets;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using NetworkChat.ChatCore;

namespace NetworkChat.Client;

public sealed partial class MainWindow
{
    private async Task PickAndSendImageAsync()
    {
        if (connection is not { } target || session is not { } lifetime || sending) return;
        if (!target.SupportsImages)
        {
            StatusText.Text = "Сервер не поддерживает фото. Перезапусти его из обновлённого проекта.";
            return;
        }
        sending = true;
        var token = lifetime.Token;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выбрать изображение",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("PNG и JPEG") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.PNG", "*.JPG", "*.JPEG"] }]
            });
            if (files.Count == 0 || !ReferenceEquals(target, connection)) return;
            using var file = files[0];
            await using var stream = await file.OpenReadAsync();
            var bytes = await ChatImage.ReadAsync(stream, token);
            var name = ChatImage.VerifiedName(file.Name, bytes);
            if (name is null) throw new InvalidDataException(ChatImage.Error);
            using var preview = await Task.Run(() => DecodePreview(bytes), token);
            if (preview is null) throw new InvalidDataException("Не удалось открыть выбранное изображение.");
            await Task.Run(() => target.SendImageAsync(name, bytes, token), token);
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException e)
        {
            StatusText.Text = e.Message;
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or UnauthorizedAccessException)
        {
            StatusText.Text = "Не удалось отправить изображение.";
        }
        finally { sending = false; }
    }

    private async Task SaveSelectedImageAsync()
    {
        if (MessagesList.SelectedItem is not MessageRow { Image: { } bytes, FileName: { } name }) return;
        try
        {
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить изображение",
                SuggestedFileName = name,
                DefaultExtension = Path.GetExtension(name).TrimStart('.'),
                ShowOverwritePrompt = true
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await stream.WriteAsync(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            StatusText.Text = "Не удалось сохранить изображение.";
        }
    }

    private static Bitmap? DecodePreview(byte[] data)
    {
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            return Bitmap.DecodeToWidth(stream, 280);
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
