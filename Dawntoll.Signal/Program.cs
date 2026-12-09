using Dawntoll.Signal;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using Dawntoll.Signaling;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20), KeepAliveTimeout = TimeSpan.FromSeconds(20) });
var rooms = new ConcurrentDictionary<string, SignalRoom>();
app.MapMethods("/signal", ["GET", "CONNECT"], async (HttpContext http) =>
{
    if (!http.WebSockets.IsWebSocketRequest) { http.Response.StatusCode = 400; return; }
    using var raw = await http.WebSockets.AcceptWebSocketAsync();
    using var socket = new SignalSocket(raw);
    using var handshake = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
    handshake.CancelAfter(TimeSpan.FromSeconds(10));
    try
    {
        var hello = await socket.ReadAsync(handshake.Token);
        if (hello.Data is not { Length: 64 } key || !key.All(char.IsAsciiHexDigit)) return;
        if (hello.Kind == "host")
        {
            var id = SignalSocket.Room(key);
            using var room = new SignalRoom(socket);
            if (!rooms.TryAdd(id, room)) { await socket.SendAsync(new("busy"), handshake.Token); return; }
            try { await room.HostAsync(http.RequestAborted); }
            finally { rooms.TryRemove(id, out _); }
        }
        else if (hello.Kind == "guest" && rooms.TryGetValue(key, out var room))
            await room.GuestAsync(socket, hello.Name, http.RequestAborted);
        else await socket.SendAsync(new("offline"), handshake.Token);
    }
    catch (Exception error) when (error is IOException or WebSocketException or JsonException or OperationCanceledException or ObjectDisposedException) { }
});
app.Run();
