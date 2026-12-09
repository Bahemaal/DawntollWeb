using System.Text.Json;
using Dawntoll.Core;

var checks = new List<(string Name, Func<Task> Run)>();
void Check(string name, Action run) => checks.Add((name, () => { run(); return Task.CompletedTask; }));
void Assert(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
void Reject(string code, Action run)
{
    try { run(); }
    catch (ConnectionException error) { Assert(error.Code == code, $"Expected {code}, got {error.Code}"); return; }
    throw new Exception($"Expected {code}");
}
async Task RejectAsync(string code, Func<Task> run)
{
    try { await run(); }
    catch (ConnectionException error) { Assert(error.Code == code, $"Expected {code}, got {error.Code}"); return; }
    throw new Exception($"Expected {code}");
}

Check("typed links round trip across project domains", () =>
{
    var id = Guid.NewGuid().ToString();
    var token = SignalCodec.Encode(new("offer", "v=0\r\na=ice-ufrag:пример🌅\r\n"), id);
    Assert(token.StartsWith("invite="));
    var link = SignalCodec.Link(token, "https://example.org/DawntollWeb/?ignored=1#old");
    var decoded = SignalCodec.Decode(link, "offer");
    Assert(decoded.SessionId == id && decoded.Sdp.Contains("пример🌅"));
    Assert(!link.Contains("ignored"));
});

Check("legacy JavaScript deflate links remain readable", () =>
{
    var legacy = "JchNCoMwEAbQu3zrDCStvwMeoHfIJk0mQRCVxAoi3r2Ib_lO7GCjUKSUcZk_AQxtXu-qblrqevelygehLmpDz97pAxS2YxUwlhglQ6GEFYx90Dbb2Q2jF_rF7BJPkpw_7sX1Bw";
    var signal = SignalCodec.Decode(legacy, "offer");
    Assert(signal.SessionId == "01234567-89ab-4cde-8f01-23456789abcd");
    Assert(signal.Sdp == "v=0\r\na=ice-ufrag:legacy\r\n");
});

Check("wrong types, changed labels and corrupt links are distinct", () =>
{
    var id = Guid.NewGuid().ToString();
    var offer = SignalCodec.Encode(new("offer", "offer"), id);
    var answer = SignalCodec.Encode(new("answer", "answer"), id);
    Assert(answer.StartsWith("answer="));
    Reject("SIGNAL_WRONG_TYPE", () => SignalCodec.Decode(offer, "answer"));
    Reject("SIGNAL_WRONG_TYPE", () => SignalCodec.Decode(answer, "offer"));
    Reject("SIGNAL_LABEL_MISMATCH", () => SignalCodec.Decode(offer.Replace("invite=", "answer=")));
    Reject("SIGNAL_CORRUPT", () => SignalCodec.Decode("bad-link"));
    Reject("SIGNAL_FORMAT_INVALID", () => SignalCodec.Decode("not a link"));
    Reject("SIGNAL_TOO_LARGE", () => SignalCodec.Decode(new string('a', 24001)));
    var large = SignalCodec.Encode(new("offer", new string('a', 30000)), id);
    Reject("SIGNAL_CORRUPT", () => SignalCodec.Decode(large));
    Assert(SignalCodec.Decode(offer[7..]).Type == "offer");
});

Check("chat validates envelopes without interpreting HTML", () =>
{
    var packet = ChatProtocol.Create(" <script>Привет 🌅</script> ");
    Assert(ChatProtocol.Parse(ChatProtocol.Encode(packet))?.Text == "<script>Привет 🌅</script>");
    Reject("MESSAGE_INVALID", () => ChatProtocol.Create(" "));
    Reject("MESSAGE_INVALID", () => ChatProtocol.Create(new string('x', 1001)));
    foreach (var payload in new[] { "{}", "{", "null", "{\"v\":1,\"kind\":\"chat\",\"id\":\"x\",\"text\":[]}", new string('a', 8001) }) Assert(ChatProtocol.Parse(payload) == null);
});

checks.Add(("session accepts only one answer for its invitation", async () =>
{
    var peer = new FakePeer();
    await using var host = new CrewSession(() => peer);
    var offer = SignalCodec.Decode(await host.HostAsync());
    await RejectAsync("SIGNAL_WRONG_TYPE", () => host.AcceptAsync(SignalCodec.Encode(new("offer", "offer"), offer.SessionId)));
    await RejectAsync("SESSION_MISMATCH", () => host.AcceptAsync(SignalCodec.Encode(new("answer", "answer"), Guid.NewGuid().ToString())));
    Assert(peer.Accepted == 0);
    await host.AcceptAsync(SignalCodec.Encode(new("answer", "answer"), offer.SessionId));
    Assert(peer.Accepted == 1);
    await RejectAsync("ANSWER_ALREADY_ACCEPTED", () => host.AcceptAsync(SignalCodec.Encode(new("answer", "answer"), offer.SessionId)));
}));

checks.Add(("guest response preserves identity", async () =>
{
    await using var guest = new CrewSession(() => new FakePeer());
    var id = Guid.NewGuid().ToString();
    var response = await guest.JoinAsync(SignalCodec.Encode(new("offer", "offer"), id));
    var answer = SignalCodec.Decode(response, "answer");
    Assert(answer.SessionId == id);
    await RejectAsync("SIGNAL_WRONG_TYPE", () => guest.JoinAsync(response));
}));

checks.Add(("replaced sessions reject stale events and duplicate packets", async () =>
{
    var peers = new List<FakePeer>();
    await using var session = new CrewSession(() => { var peer = new FakePeer(); peers.Add(peer); return peer; });
    var messages = new List<ChatMessage>();
    var states = new List<string>();
    session.MessageReceived += messages.Add;
    session.StateChanged += states.Add;
    await session.HostAsync();
    await session.HostAsync();
    Assert(peers[0].Disposed);
    var count = states.Count;
    peers[0].EmitState("connected");
    peers[0].EmitMessage(ChatProtocol.Encode(ChatProtocol.Create("stale")));
    Assert(states.Count == count && messages.Count == 0);
    var payload = ChatProtocol.Encode(ChatProtocol.Create("valid"));
    peers[1].EmitMessage(payload);
    peers[1].EmitMessage(payload);
    peers[1].EmitMessage("{}");
    Assert(messages.Count == 1);
    peers[1].IsOpen = true;
    await session.SendAsync("reply");
    Assert(ChatProtocol.Parse(peers[1].Sent.Single())?.Text == "reply");
    await session.ResetAsync();
    await RejectAsync("CHANNEL_NOT_OPEN", () => session.SendAsync("after close"));
}));

var failures = 0;
foreach (var check in checks)
{
    try { await check.Run(); Console.WriteLine($"PASS {check.Name}"); }
    catch (Exception error) { failures++; Console.Error.WriteLine($"FAIL {check.Name}: {error}"); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} passed");
return failures == 0 ? 0 : 1;

sealed class FakePeer : IPeerTransport
{
    public event Action<string>? StateChanged;
    public event Action<string>? MessageReceived;
    public event Action<ConnectionFailure>? Failed { add { } remove { } }
    public event Action<string>? Diagnostic { add { } remove { } }
    public bool IsOpen { get; set; }
    public bool Disposed { get; private set; }
    public int Accepted { get; private set; }
    public List<string> Sent { get; } = [];
    public Task<SessionDescription> OfferAsync() => Task.FromResult(new SessionDescription("offer", "offer"));
    public Task<SessionDescription> AnswerAsync(SessionDescription description) => Task.FromResult(new SessionDescription("answer", "answer"));
    public Task AcceptAsync(SessionDescription description) { Accepted++; return Task.CompletedTask; }
    public Task SendAsync(string payload) { if (!IsOpen) throw new ConnectionException("CHANNEL_NOT_OPEN", "closed"); Sent.Add(payload); return Task.CompletedTask; }
    public void EmitMessage(string payload) => MessageReceived?.Invoke(payload);
    public void EmitState(string state) => StateChanged?.Invoke(state);
    public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
}
