using System.Threading.Channels;
using Dawntoll.Signaling;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Dawntoll.Web.Signaling;

internal enum SignalEventKind { Join, Offer, Answer, Accepted, Rejected, Gone }
internal sealed record SignalEvent(SignalEventKind Kind, Guid Peer = default, string? Data = null, int Name = 0);

internal sealed class HubLink : ICrewClient, IAsyncDisposable
{
    private readonly Channel<SignalEvent> _events = Channel.CreateUnbounded<SignalEvent>();
    public HubConnection Hub { get; }

    public HubLink(string endpoint)
    {
        var address = new UriBuilder(endpoint);
        address.Scheme = address.Scheme == "wss" ? "https" : "http";
        Hub = new HubConnectionBuilder().WithUrl(address.Uri, options =>
        {
            options.Transports = HttpTransportType.WebSockets;
            options.SkipNegotiation = true;
        }).Build();
        Hub.On<Guid, int>(nameof(GuestJoined), GuestJoined);
        Hub.On<string>(nameof(OfferReceived), OfferReceived);
        Hub.On<Guid, string>(nameof(AnswerReceived), AnswerReceived);
        Hub.On(nameof(Accepted), Accepted);
        Hub.On<string>(nameof(Rejected), Rejected);
        Hub.On<Guid>(nameof(GuestLeft), GuestLeft);
        Hub.Closed += error => { _events.Writer.TryComplete(error); return Task.CompletedTask; };
    }

    public Task GuestJoined(Guid peer, int name) => Add(new(SignalEventKind.Join, peer, Name: name));
    public Task OfferReceived(string offer) => Add(new(SignalEventKind.Offer, Data: offer));
    public Task AnswerReceived(Guid peer, string answer) => Add(new(SignalEventKind.Answer, peer, answer));
    public Task Accepted() => Add(new(SignalEventKind.Accepted));
    public Task Rejected(string code) => Add(new(SignalEventKind.Rejected, Data: code));
    public Task GuestLeft(Guid peer) => Add(new(SignalEventKind.Gone, peer));
    private Task Add(SignalEvent message) => _events.Writer.WriteAsync(message).AsTask();
    public ValueTask<SignalEvent> ReadAsync(CancellationToken token) => _events.Reader.ReadAsync(token);
    public ValueTask DisposeAsync() => Hub.DisposeAsync();
}
