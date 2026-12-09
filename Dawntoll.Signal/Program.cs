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

sealed class SignalRoom(SignalSocket host) : IDisposable
{
    private readonly ConcurrentDictionary<Guid, SignalSocket> _guests = [];
    private readonly SemaphoreSlim _places = new(10);
    private readonly CancellationTokenSource _closed = new();

    public async Task HostAsync(CancellationToken token)
    {
        await host.SendAsync(new("ready"), token);
        while (true)
        {
            var message = await host.ReadAsync(token);
            if (message.Kind is not ("offer" or "error" or "accepted") || !_guests.TryGetValue(message.Peer, out var guest)) continue;
            try { await guest.SendAsync(message, token); }
            catch (Exception error) when (error is IOException or WebSocketException or ObjectDisposedException) { }
        }
    }

    public async Task GuestAsync(SignalSocket socket, int name, CancellationToken token)
    {
        if (!_places.Wait(0)) { await socket.SendAsync(new("busy"), token); return; }
        var id = Guid.NewGuid();
        try
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token, _closed.Token);
            attempt.CancelAfter(TimeSpan.FromMinutes(2));
            _guests.TryAdd(id, socket);
            await host.SendAsync(new("join", id, Name: name), attempt.Token);
            var answer = await socket.ReadAsync(attempt.Token);
            if (answer.Kind != "answer") return;
            await host.SendAsync(answer with { Peer = id }, attempt.Token);
            await socket.ReadAsync(attempt.Token);
        }
        finally
        {
            _guests.TryRemove(id, out _);
            _places.Release();
            if (!_closed.IsCancellationRequested)
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await host.SendAsync(new("gone", id), deadline.Token);
            }
        }
    }

    public void Dispose() => _closed.Cancel();
}
