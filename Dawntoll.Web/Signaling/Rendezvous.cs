using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using System.Net.WebSockets;
using Dawntoll.Signaling;

namespace Dawntoll.Web.Signaling;

public sealed class Rendezvous(CrewLobby lobby, SignalRoute route, Guid crew, int captain, Action<string> status) : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private CrewCheckpoint? _saved;
    public void Start(CrewCheckpoint? checkpoint)
    {
        _saved = checkpoint;
        _loop = RunAsync(_stop.Token);
    }

    private async Task RunAsync(CancellationToken token)
    {
        var delay = 1;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (route.HostKey == null && lobby.GuestOnline)
                    {
                        _saved ??= CrewLobby.Load(lobby.Save());
                        delay = 1;
                        await Task.Delay(750, token);
                        continue;
                    }
                    using var client = new ClientWebSocket();
                    using var connect = CancellationTokenSource.CreateLinkedTokenSource(token);
                    connect.CancelAfter(TimeSpan.FromSeconds(15));
                    await client.ConnectAsync(new Uri(route.Endpoint), connect.Token);
                    using var socket = new SignalSocket(client);
                    if (route.HostKey != null) await HostAsync(socket, token);
                    else await GuestAsync(socket, token);
                    delay = 1;
                }
                catch (ConnectionException error) when (error.Code is "GAME_STARTED" or "RETURN_UNKNOWN" or "CREW_FULL" or "ORIGINAL_CREW_REQUIRED")
                {
                    status(error.ToString());
                    return;
                }
                catch (Exception error) when (!token.IsCancellationRequested)
                {
                    status(error is ConnectionException known ? known.ToString() : "Связь с сервером подключения прервана. Повторяем попытку.");
                    await Task.Delay(TimeSpan.FromSeconds(delay), token);
                    delay = Math.Min(8, delay * 2);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) when (token.IsCancellationRequested) { }
    }

    private async Task HostAsync(SignalSocket socket, CancellationToken token)
    {
        await socket.SendAsync(new("host", Data: route.HostKey), token);
        if ((await socket.ReadAsync(token)).Kind != "ready") throw new IOException();
        status("Сервер подключения на связи. Передайте одну ссылку всем гостям.");
        using var connected = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = new Dictionary<Guid, Task>();
        try
        {
            while (true)
            {
                var msg = await socket.ReadAsync(token);
                try
                {
                    if (msg.Kind == "join")
                    {
                        pending.Add(msg.Peer, PrepareOfferAsync(socket, msg, connected.Token));
                    }
                    else if (msg.Kind == "answer" && pending.ContainsKey(msg.Peer))
                    {
                        await pending[msg.Peer];
                        var answer = msg.Data ?? "";
                        var seats = CrewLobby.Read(SignalCodec.Decode(answer, "answer")).Seats;
                        if (seats.Length != 1 || seats[0].Seat != msg.Peer) throw new ConnectionException("SESSION_MISMATCH", "Ответ другого участника.");
                        await lobby.AcceptAsync(answer);
                        await socket.SendAsync(new("accepted", msg.Peer), token);
                    }
                    else if (msg.Kind == "gone" && pending.Remove(msg.Peer, out var preparation))
                    {
                        await lobby.CancelPendingAsync(msg.Peer);
                        await preparation;
                    }
                }
                catch (ConnectionException error) { await socket.SendAsync(new("error", msg.Peer, error.Code), token); }
            }
        }
        finally
        {
            connected.Cancel();
            foreach (var id in pending.Keys) await lobby.CancelPendingAsync(id);
            await Task.WhenAll(pending.Values);
        }
    }

    private async Task PrepareOfferAsync(SignalSocket socket, SignalMessage request, CancellationToken token)
    {
        try
        {
            if (request.Name == 0 && lobby.Started) throw new ConnectionException("GAME_STARTED", "Игра уже началась.");
            var offer = request.Name == 0 ? await lobby.InviteAsync(request.Peer) : await lobby.ReturnInviteAsync(request.Name, request.Peer);
            await socket.SendAsync(new("offer", request.Peer, offer), token);
        }
        catch (ConnectionException error)
        {
            await socket.SendAsync(new("error", request.Peer, error.Code), token);
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task GuestAsync(SignalSocket socket, CancellationToken token)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
        attempt.CancelAfter(TimeSpan.FromSeconds(110));
        var cancel = attempt.Token;
        await socket.SendAsync(new("guest", Data: route.Room, Name: _saved?.Name ?? 0), cancel);
        var offer = await ResponseAsync(socket, "offer", cancel);
        var envelope = SignalCodec.Decode(offer.Data ?? "", "offer");
        if (envelope.SessionId != crew.ToString() || envelope.CallsignId != captain)
            throw new ConnectionException("SESSION_MISMATCH", "Сервер вернул приглашение другого экипажа.");
        var answer = await lobby.JoinAsync(offer.Data!, _saved, route);
        cancel.ThrowIfCancellationRequested();
        await socket.SendAsync(new("answer", Data: answer), cancel);
        await ResponseAsync(socket, "accepted", cancel);
        while (!lobby.GuestOnline) await Task.Delay(150, cancel);
        _saved = CrewLobby.Load(lobby.Save());
    }

    private static async Task<SignalMessage> ResponseAsync(SignalSocket socket, string kind, CancellationToken token)
    {
        var msg = await socket.ReadAsync(token);
        if (msg.Kind == kind) return msg;
        var code = msg.Kind == "error" ? msg.Data : null;
        throw new ConnectionException(code ?? "SERVER_UNAVAILABLE", code switch
        {
            "GAME_STARTED" => "Игра уже началась.",
            "ORIGINAL_CREW_REQUIRED" => "Продолжить рейс могут только участники прежнего экипажа. Откройте приглашение в браузере с сохранением этого мира.",
            "CREW_FULL" => "Все места экипажа заняты.",
            "RETURN_UNKNOWN" => "Хост не нашёл прежнее место.",
            _ => "Хост пока недоступен. Повторяем подключение."
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_loop != null) await _loop;
        _stop.Dispose();
    }
}
