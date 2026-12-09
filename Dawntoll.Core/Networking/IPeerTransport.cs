namespace Dawntoll.Core.Networking;

public sealed record ConnectionFailure(string Code, string Message);

public interface IPeerTransport : IAsyncDisposable
{
    event Action<string>? StateChanged;
    event Action<string>? MessageReceived;
    event Action<ConnectionFailure>? Failed;
    event Action<string>? Diagnostic;
    bool IsOpen { get; }
    Task<SessionDescription> OfferAsync();
    Task<SessionDescription> AnswerAsync(SessionDescription description);
    Task AcceptAsync(SessionDescription description);
    Task SendAsync(string payload);
}
