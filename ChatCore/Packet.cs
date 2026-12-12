namespace NetworkChat.ChatCore;

public record Packet(string Type, string? Name = null, string? Text = null,
    DateTimeOffset? Time = null, string[]? Users = null);

public static class PacketType
{
    public const string Join = "join";
    public const string Welcome = "welcome";
    public const string Chat = "chat";
    public const string Notice = "notice";
    public const string Roster = "roster";
    public const string Error = "error";
}
