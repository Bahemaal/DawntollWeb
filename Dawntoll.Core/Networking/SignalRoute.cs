using System.Net;
using System.Security.Cryptography;
using Dawntoll.Signaling;

namespace Dawntoll.Core.Networking;

public sealed record SignalRoute(string Endpoint, string Room, string? HostKey = null)
{
    public static Uri Address(string input, bool securePage)
    {
        input = input.Trim();
        if (!input.Contains("://"))
        {
            if (!input.StartsWith('[') && IPAddress.TryParse(input, out var address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                input = $"[{address}]";
            input = (securePage ? "wss://" : "ws://") + input;
        }
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss" or "http" or "https")
            || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.Query.Length != 0 || uri.Host.Length == 0)
            throw new ConnectionException("SERVER_ADDRESS", "Укажите адрес сервера или IP с портом.");
        var secure = uri.Scheme is "wss" or "https";
        if (securePage && !secure) throw new ConnectionException("SERVER_TLS", "Для страницы HTTPS укажите сервер с TLS (wss://).");
        return new UriBuilder(uri) { Scheme = secure ? "wss" : "ws", Port = uri.Port, Path = uri.AbsolutePath == "/" ? "/signal" : uri.AbsolutePath }.Uri;
    }

    public static SignalRoute Create(string input, bool securePage)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        return new(Address(input, securePage).AbsoluteUri, SignalSocket.Room(key), key);
    }

    public string Invitation(Guid crew, int captain) =>
        SignalCodec.Encode(new("offer", $"signal:{Room}|{Endpoint}"), crew.ToString(), captain);

    public static SignalRoute? From(SignalEnvelope offer, bool securePage)
    {
        if (!offer.Sdp.StartsWith("signal:", StringComparison.Ordinal)) return null;
        var parts = offer.Sdp[7..].Split('|', 2);
        if (parts.Length != 2 || parts[0].Length != 64 || !parts[0].All(char.IsAsciiHexDigit))
            throw new ConnectionException("SERVER_INVITE", "Приглашение сервера повреждено.");
        return new(Address(parts[1], securePage).AbsoluteUri, parts[0]);
    }
}
