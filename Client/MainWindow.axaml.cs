using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using NetworkChat.ChatCore;

namespace NetworkChat.Client;

public sealed partial class MainWindow : Window
{
    private CancellationTokenSource? session;
    private ChatConnection? connection;
    private bool sending;

    public MainWindow()
    {
        InitializeComponent();
        InitDisplay();
        ConnectButton.Click += async (_, _) => await ConnectAsync();
        DisconnectButton.Click += (_, _) => session?.Cancel();
        SendButton.Click += async (_, _) => await SendAsync();
        InputBox.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SendAsync();
        };
        Closed += (_, _) => session?.Cancel();
    }

    private async Task ConnectAsync()
    {
        if (session is not null) return;
        var name = NameBox.Text?.Trim() ?? "";
        if (!IPAddress.TryParse(HostBox.Text?.Trim(), out var ip) ||
            !int.TryParse(PortBox.Text, out var port) || port is < 1 or > 65535 ||
            name.Length == 0)
        {
            StatusText.Text = "Введи корректные IP-адрес, порт и имя.";
            return;
        }

        using var lifetime = new CancellationTokenSource();
        session = lifetime;
        var status = "Соединение с сервером потеряно.";
        SetControls("Подключение…");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var connected = await ChatConnection.ConnectAsync(ip, port, name, timeout.Token);
            connection = connected;
            ClearSession();
            SetControls($"Подключён как {name}");
            InputBox.Focus();
            while (await connected.ReadAsync(lifetime.Token) is { } packet)
                ShowPacket(packet);
        }
        catch (OperationCanceledException)
        {
            status = lifetime.IsCancellationRequested ? "Отключён." : "Сервер не ответил вовремя.";
        }
        catch (InvalidDataException e)
        {
            status = e.Message;
        }
        catch (Exception e) when (e is IOException or SocketException or JsonException or DecoderFallbackException or ObjectDisposedException)
        {
            status = connection is null ? "Не удалось подключиться к серверу." : "Соединение с сервером потеряно.";
        }
        finally
        {
            connection = null;
            session = null;
            ClearUsers();
            SetControls(status);
        }
    }

    private async Task SendAsync()
    {
        var text = InputBox.Text?.Trim();
        if (connection is not { } target || session is not { } lifetime ||
            string.IsNullOrEmpty(text) || sending) return;
        sending = true;
        try
        {
            await target.SendAsync(text, lifetime.Token);
            if (ReferenceEquals(target, connection) && InputBox.Text?.Trim() == text)
                InputBox.Clear();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
            if (ReferenceEquals(target, connection))
                StatusText.Text = "Не удалось отправить сообщение.";
        }
        finally { sending = false; }
    }

    private void SetControls(string status)
    {
        StatusText.Text = status;
        ConnectButton.IsEnabled = session is null;
        DisconnectButton.IsEnabled = session is not null;
        HostBox.IsEnabled = PortBox.IsEnabled = NameBox.IsEnabled = session is null;
        InputBox.IsEnabled = SendButton.IsEnabled = connection is not null;
    }
}
