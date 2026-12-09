using System.Collections.Concurrent;
using System.Net.WebSockets;
using Dawntoll.Signaling;

namespace Dawntoll.Signal;

internal sealed class SignalRoom(SignalSocket host) : IDisposable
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
