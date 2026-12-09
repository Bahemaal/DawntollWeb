namespace Dawntoll.Core;

public sealed class CrewSession(Func<IPeerTransport> createTransport) : IAsyncDisposable
{
    public Callsign LocalName { get; private set; } = Callsign.Choose([]);
    public Callsign? RemoteName { get; private set; }
    private IPeerTransport? _transport;
    private string? _sessionId;
    private bool _host;
    private bool _accepted;
    private readonly HashSet<string> _seen = [];
    private readonly Queue<string> _seenOrder = [];

    public event Action<string>? StateChanged;
    public event Action<ChatMessage>? MessageReceived;
    public event Action<ConnectionFailure>? Failed;
    public event Action<string>? Diagnostic;
    public event Action<bool>? RemoteInputChanged;

    public Task ReportInputAsync(bool gamepad) => _transport is { IsOpen: true } peer
        ? peer.SendAsync(gamepad ? "input/gamepad" : "input/mouse")
        : Task.CompletedTask;

    private async Task<IPeerTransport> StartAsync(bool host, string sessionId)
    {
        await ResetAsync();
        _host = host;
        _sessionId = sessionId;
        var transport = createTransport();
        _transport = transport;
        transport.StateChanged += state => { if (_transport == transport) StateChanged?.Invoke(state); };
        transport.Failed += failure => { if (_transport == transport) Failed?.Invoke(failure); };
        transport.Diagnostic += detail => { if (_transport == transport) Diagnostic?.Invoke(detail); };
        transport.MessageReceived += payload =>
        {
            if (_transport != transport) return;
            if (payload is "input/gamepad" or "input/mouse")
            {
                RemoteInputChanged?.Invoke(payload == "input/gamepad");
                return;
            }
            var packet = ChatProtocol.Parse(payload);
            if (packet == null || !Remember(packet.Id)) return;
            MessageReceived?.Invoke(new(packet.Id, packet.Text, false, DateTimeOffset.Now));
        };
        StateChanged?.Invoke("gathering");
        return transport;
    }

    public async Task<string> HostAsync()
    {
        var id = Guid.NewGuid().ToString();
        var transport = await StartAsync(true, id);
        var description = await transport.OfferAsync();
        EnsureCurrent(transport);
        StateChanged?.Invoke("waiting");
        return SignalCodec.Encode(description, id, LocalName.Id);
    }

    public async Task<string> JoinAsync(string input)
    {
        var signal = SignalCodec.Decode(input, "offer");
        var transport = await StartAsync(false, signal.SessionId);
        RemoteName = Callsign.Get(signal.CallsignId);
        if (LocalName == RemoteName) LocalName = Callsign.Choose([RemoteName.Id]);
        var description = await transport.AnswerAsync(new(signal.Type, signal.Sdp));
        EnsureCurrent(transport);
        return SignalCodec.Encode(description, signal.SessionId, LocalName.Id);
    }

    public async Task AcceptAsync(string input)
    {
        var signal = SignalCodec.Decode(input, "answer");
        var transport = _transport;
        if (!_host || transport == null) throw new ConnectionException("SESSION_NOT_HOST", "Ответ нужно вставить в исходную вкладку хоста.");
        if (_accepted) throw new ConnectionException("ANSWER_ALREADY_ACCEPTED", "Ответ уже принят. Для другого гостя создайте новое приглашение.");
        if (signal.SessionId != _sessionId) throw new ConnectionException("SESSION_MISMATCH", "Этот ответ относится к другому приглашению. Попросите гостя открыть текущее приглашение.");
        RemoteName = Callsign.Get(signal.CallsignId);
        await transport.AcceptAsync(new(signal.Type, signal.Sdp));
        EnsureCurrent(transport);
        _accepted = true;
        if (!transport.IsOpen) StateChanged?.Invoke("connecting");
    }

    public async Task SendAsync(string text)
    {
        var transport = _transport ?? throw new ConnectionException("CHANNEL_NOT_OPEN", "Сначала установите соединение.");
        var packet = ChatProtocol.Create(text);
        await transport.SendAsync(ChatProtocol.Encode(packet));
        EnsureCurrent(transport);
        Remember(packet.Id);
        MessageReceived?.Invoke(new(packet.Id, packet.Text, true, DateTimeOffset.Now));
    }

    private void EnsureCurrent(IPeerTransport transport)
    {
        if (_transport != transport) throw new ConnectionException("SESSION_CANCELLED", "Эта сессия уже закрыта.");
    }

    private bool Remember(string id)
    {
        if (!_seen.Add(id)) return false;
        _seenOrder.Enqueue(id);
        if (_seenOrder.Count > 300) _seen.Remove(_seenOrder.Dequeue());
        return true;
    }

    public async Task ResetAsync()
    {
        var transport = _transport;
        _transport = null;
        _accepted = false;
        _sessionId = null;
        RemoteName = null;
        _seen.Clear();
        _seenOrder.Clear();
        if (transport != null) await transport.DisposeAsync();
        StateChanged?.Invoke("idle");
    }

    public async ValueTask DisposeAsync() => await ResetAsync();
}
