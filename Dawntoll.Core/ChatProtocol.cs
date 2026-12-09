using System.Text.Json;

namespace Dawntoll.Core;

public sealed record ChatPacket(int V, string Kind, string Id, string Text);
public sealed record ChatMessage(string Id, string Text, bool Local, DateTimeOffset ReceivedAt);

public static class ChatProtocol
{
    public const int MaximumLength = 1000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ChatPacket Create(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaximumLength)
            throw new ConnectionException("MESSAGE_INVALID", "Сообщение должно содержать от 1 до 1000 символов.");
        return new(1, "chat", Guid.NewGuid().ToString(), text.Trim());
    }

    public static string Encode(ChatPacket packet) => JsonSerializer.Serialize(packet, Json);

    public static ChatPacket? Parse(string payload)
    {
        if (payload.Length > 8000) return null;
        try
        {
            var packet = JsonSerializer.Deserialize<ChatPacket>(payload, Json);
            return packet is { V: 1, Kind: "chat", Id.Length: > 0 and <= 64, Text.Length: > 0 and <= MaximumLength } && !string.IsNullOrWhiteSpace(packet.Text) ? packet : null;
        }
        catch (JsonException) { return null; }
    }
}
