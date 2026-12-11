using Dawntoll.Core.Networking;

namespace Dawntoll.Tests;

internal sealed class FakePeer : IPeerTransport
{
    public event Action<string>? StateChanged;
    public event Action<string>? MessageReceived;
    public event Action<ConnectionFailure>? Failed { add { } remove { } }
    public event Action<string>? Diagnostic { add { } remove { } }
    public bool IsOpen { get; set; }
    public bool Disposed { get; private set; }
    public int Accepted { get; private set; }
    public FakePeer? Other { get; private set; }
    public void Connect(FakePeer other)
    {
        Other = other;
        other.Other = this;
        IsOpen = other.IsOpen = true;
        other.EmitState("connected");
        EmitState("connected");
    }

    public Task<SessionDescription> OfferAsync() => Task.FromResult(new SessionDescription("offer", "offer"));
    public Task<SessionDescription> AnswerAsync(SessionDescription description) => Task.FromResult(new SessionDescription("answer", "answer"));
    public Task AcceptAsync(SessionDescription description) { Accepted++; return Task.CompletedTask; }
    public Task SendAsync(string payload) { if (!IsOpen) throw new ConnectionException("CHANNEL_NOT_OPEN", "closed"); Other?.EmitMessage(payload); return Task.CompletedTask; }
    public void EmitMessage(string payload) => MessageReceived?.Invoke(payload);
    public void EmitState(string state) => StateChanged?.Invoke(state);
    public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
}
