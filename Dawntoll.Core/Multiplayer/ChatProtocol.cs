namespace Dawntoll.Core.Multiplayer;

public sealed record ChatMessage(string Id, string Text, bool Local, DateTimeOffset ReceivedAt, string Author);

public static class ChatProtocol
{
    public const int MaximumLength = 1000;

    public static bool IsValid(string? text) => !string.IsNullOrWhiteSpace(text) && text.Length <= MaximumLength;
}
