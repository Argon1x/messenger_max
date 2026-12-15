namespace NetworkChat.ChatCore;

public record Packet(string Type, string? Name = null, string? Text = null,
    DateTimeOffset? Time = null, string[]? Users = null, Guid? MessageId = null, byte[]? Image = null, string? FileName = null, bool SupportsImages = false);

public static class PacketType
{
    public const string Join = "join";
    public const string Welcome = "welcome";
    public const string Chat = "chat";
    public const string Image = "image";
    public const string History = "history";
    public const string Edit = "edit";
    public const string Delete = "delete";
    public const string Notice = "notice";
    public const string Roster = "roster";
    public const string Error = "error";
}
