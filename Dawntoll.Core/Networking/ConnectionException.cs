namespace Dawntoll.Core.Networking;

public sealed class ConnectionException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;

    public override string ToString() => $"{Message} [{Code}]";
}
