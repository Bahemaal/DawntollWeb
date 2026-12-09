using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dawntoll.Signaling;

public sealed record SignalMessage(string Kind, Guid Peer = default, string? Data = null, int Name = 0);

[JsonSerializable(typeof(SignalMessage))]
internal partial class SignalMessageJson : JsonSerializerContext;

public sealed class SignalSocket(WebSocket socket) : IDisposable
{
    private readonly SemaphoreSlim _writer = new(1, 1);
    public static string Room(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public async Task SendAsync(SignalMessage message, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, SignalMessageJson.Default.SignalMessage);
        await _writer.WaitAsync(token);
        try { await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, token); }
        finally { _writer.Release(); }
    }

    public async Task<SignalMessage> ReadAsync(CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        while (true)
        {
            var result = await socket.ReceiveAsync(chunk.AsMemory(), token);
            if (result.MessageType != WebSocketMessageType.Text || buffer.Length + result.Count > 65536)
                throw new IOException("Сеанс сигнализации закрыт.");
            buffer.Write(chunk, 0, result.Count);
            if (result.EndOfMessage) break;
        }
        return JsonSerializer.Deserialize(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), SignalMessageJson.Default.SignalMessage)
            ?? throw new JsonException();
    }

    public void Dispose() => socket.Dispose();
}
