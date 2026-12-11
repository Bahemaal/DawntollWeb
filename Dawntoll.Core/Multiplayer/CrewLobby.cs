using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using System.Text.Json;

namespace Dawntoll.Core.Multiplayer;

public sealed record CrewMember(int Name, bool Gamepad, int? PingMs = null);
public sealed record SeatDescription(Guid Seat, string Sdp);
public sealed record CrewSignal(bool Shared, int Capacity, Guid Attempt, SeatDescription[] Seats, int ReturnName = 0);
public sealed record CrewPacket(string Kind, int Name = 0, bool Gamepad = false, CrewMember[]? Members = null, string? Text = null, string? Id = null, WorldFrame? Frame = null, WorldDelta? Delta = null, PlayerOrder? Order = null, int[]? Regions = null, Supply[]? Supplies = null, int Tick = 0, DateTimeOffset? StartedAt = null, DogNaming? DogName = null);

public sealed partial class CrewLobby(Func<IPeerTransport> createTransport) : IAsyncDisposable
{
    private sealed class Seat(IPeerTransport transport)
    {
        public IPeerTransport Transport { get; } = transport;
        public Guid Attempt { get; set; }
        public int ReturnName { get; set; }
        public int LastOrderTick { get; set; }
        public int Name { get; set; }
        public bool Admitted { get; set; }
        public string? Ping { get; set; }
        public long SentAt { get; set; }
        public bool Interrupted { get; set; }
    }

    private readonly Dictionary<Guid, Seat> _seats = [];
    private readonly Dictionary<int, CrewMember> _members = [];
    private Guid _crew;
    private bool _host;
    private bool _gamepad;
    private Seat? _uplink;
    private bool _disposed;
    public Callsign LocalName { get; private set; } = Callsign.Choose([]);
    public Callsign? RemoteName { get; private set; }
    public IEnumerable<CrewMember> Members => _members.Values.OrderBy(member => member.Name);
    public bool GuestOnline => _uplink is { Interrupted: false, Transport.IsOpen: true };
    public SignalRoute? Route { get; set; }
    public bool Active => _crew != Guid.Empty;
    public bool Shared { get; private set; }
    public int Capacity { get; private set; }
    public bool Started { get; private set; }
    public bool Solo => Active && Capacity == 1;
    public DateTimeOffset? StartedAt { get; private set; }
    public bool GatheringOriginalCrew => _host && !Started && Game != null;
    public bool CanStart => _host && !Started && (!GatheringOriginalCrew ||
        Game!.State.Players.Select(p => p.Id).ToHashSet().SetEquals(_members.Keys) &&
        _seats.Values.All(seat => !seat.Admitted || (!seat.Interrupted && seat.Transport.IsOpen)));
    private int AvailableInvitations => Capacity - 1 - _passes.Count - _seats.Values.Count(s => !s.Admitted && s.ReturnName == 0);
    public bool CanInvite => _host && !Started && !GatheringOriginalCrew && AvailableInvitations > 0 && (!Shared || !_seats.Values.Any(s => s.ReturnName == 0 && s.Attempt == Guid.Empty));
    public bool CanAccept => _host && _seats.Values.Any(s => s.Attempt == Guid.Empty && (!Started || s.ReturnName != 0));
    public event Action<string>? StateChanged;
    public event Action<ChatMessage>? MessageReceived;
    public event Action<ConnectionFailure>? Failed;
    public event Action<string>? Diagnostic;
    public event Action? Changed;

    public void Create(int capacity, bool shared)
    {
        if (Active || capacity is < 2 or > 6) throw Error("CREW_INVALID", "Нельзя создать экипаж с этими параметрами.");
        CreateLocal(capacity, shared);
    }

    public Task StartSoloAsync() => StartSoloAsync(Random.Shared.Next());

    public Task StartSoloAsync(int seed)
    {
        if (Active) throw Error("CREW_INVALID", "Сначала завершите текущую сессию.");
        CreateLocal(1, false);
        return StartAsync(seed);
    }

    private void CreateLocal(int capacity, bool shared)
    {
        _crew = Guid.NewGuid();
        _host = true;
        Capacity = capacity;
        Shared = shared;
        _members.Add(LocalName.Id, new(LocalName.Id, _gamepad, 0));
        Changed?.Invoke();
    }

    private Seat Add(Guid id)
    {
        var seat = new Seat(createTransport());
        _seats.Add(id, seat);
        seat.Transport.Diagnostic += message => { if (_seats.ContainsValue(seat)) Diagnostic?.Invoke(message); };
        seat.Transport.Failed += failure => { if (_seats.ContainsValue(seat)) _ = LostAsync(id, seat, failure); };
        seat.Transport.StateChanged += state =>
        {
            if (!_seats.ContainsValue(seat)) return;
            if (state == "connected" && _host && !seat.Admitted) _ = HandlePeerAsync(id, seat, () => AdmitAsync(seat));
            if (!_host && _uplink == seat) StateChanged?.Invoke(state);
        };
        seat.Transport.MessageReceived += data => { if (_seats.ContainsValue(seat)) _ = HandlePeerAsync(id, seat, () => ReceiveAsync(seat, data)); };
        return seat;
    }

    private async Task HandlePeerAsync(Guid id, Seat seat, Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) when (error is ConnectionException or ObjectDisposedException or InvalidOperationException)
        {
            if (_seats.TryGetValue(id, out var current) && current == seat)
                await LostAsync(id, seat, new("CHANNEL_INTERRUPTED", "Операция на канале прервана. Можно восстановить место участника."));
        }
    }

    public async Task<string> InviteAsync(Guid? peer = null)
    {
        if (peer != null && Shared) throw Error("SIGNAL_MODE", "Для сервера требуется отдельное соединение с каждым гостем.");
        if (GatheringOriginalCrew) throw Error("ORIGINAL_CREW_REQUIRED", "Этот рейс может продолжить только его прежний экипаж.");
        if (!CanInvite) throw Error("CREW_FULL", "Свободных мест нет.");
        var ids = Enumerable.Range(0, Shared ? AvailableInvitations : 1).Select(_ => peer ?? Guid.NewGuid()).ToArray();
        try
        {
            var slots = await Task.WhenAll(ids.Select(async id =>
            {
                var offer = await Add(id).Transport.OfferAsync();
                var sdp = Shared ? string.Join("\r\n", offer.Sdp.Split("\r\n").Where(line => !line.StartsWith("a=candidate:") && line != "a=end-of-candidates")) : offer.Sdp;
                return new SeatDescription(id, sdp);
            }));
            return Encode("offer", new(Shared, Capacity, Guid.Empty, slots));
        }
        catch
        {
            foreach (var id in ids) await RemoveAsync(id);
            throw;
        }
    }

    private string Encode(string type, CrewSignal signal) => SignalCodec.Encode(new(type, JsonSerializer.Serialize(signal, WireJsonContext.Default.CrewSignal)), _crew.ToString(), LocalName.Id);

    public static CrewSignal Read(SignalEnvelope envelope)
    {
        CrewSignal? signal;
        try { signal = JsonSerializer.Deserialize(envelope.Sdp, WireJsonContext.Default.CrewSignal); }
        catch (JsonException) { signal = null; }
        if (signal == null || signal.Capacity is < 2 or > 6 || signal.Seats == null || signal.Seats.Length < 1 || signal.Seats.Length >= signal.Capacity
            || ((!signal.Shared || signal.ReturnName != 0) && signal.Seats.Length != 1)
            || (signal.ReturnName != 0 && !Callsign.IsValid(signal.ReturnName))
            || signal.Seats.Any(s => s == null || s.Seat == Guid.Empty || string.IsNullOrEmpty(s.Sdp))
            || signal.Seats.Select(s => s.Seat).Distinct().Count() != signal.Seats.Length
            || (signal.Attempt == Guid.Empty) != (envelope.Type == "offer"))
            throw Error("SIGNAL_DATA_INVALID", "Параметры гостевых мест повреждены.");
        return signal;
    }

    public async Task<string> JoinAsync(string input, CrewCheckpoint? saved = null, SignalRoute? route = null)
    {
        var envelope = SignalCodec.Decode(input, "offer");
        var offer = Read(envelope);
        await ResetAsync();
        Route = route;
        _crew = Guid.Parse(envelope.SessionId);
        if (offer.ReturnName != 0)
        {
            if (saved == null || saved.Host || saved.Crew != _crew || saved.Name != offer.ReturnName)
                throw Error("RETURN_MISMATCH", "Для этого места нужны данные прежней гостевой вкладки.");
            _returning = saved;
            LocalName = Callsign.Get(saved.Name);
        }
        RemoteName = Callsign.Get(envelope.CallsignId);
        Shared = offer.Shared;
        Capacity = offer.Capacity;
        try
        {
            var answers = await Task.WhenAll(offer.Seats.Select(async s =>
                new SeatDescription(s.Seat, (await Add(s.Seat).Transport.AnswerAsync(new("offer", s.Sdp))).Sdp)));
            return Encode("answer", offer with { Attempt = Guid.NewGuid(), Seats = answers });
        }
        catch { await ResetAsync(); throw; }
    }

    public async Task AcceptAsync(string input)
    {
        var envelope = SignalCodec.Decode(input, "answer");
        var answer = Read(envelope);
        if (!_host || envelope.SessionId != _crew.ToString() || answer.Shared != Shared || answer.Capacity != Capacity)
            throw Error("SESSION_MISMATCH", "Ответ другого экипажа или режима приглашений.");
        if ((Started || GatheringOriginalCrew) && answer.ReturnName == 0) throw Error("GAME_STARTED", "Игра уже началась.");
        if (_seats.Values.Any(s => s.Attempt == answer.Attempt)) throw Error("ANSWER_ALREADY_ACCEPTED", "Этот ответ уже принят.");
        var target = answer.Seats.FirstOrDefault(s => _seats.TryGetValue(s.Seat, out var seat) && seat.Attempt == Guid.Empty && seat.ReturnName == answer.ReturnName);
        if (answer.ReturnName == 0 && _passes.Count + _seats.Values.Count(s => !s.Admitted && s.Attempt != Guid.Empty && s.ReturnName == 0) >= Capacity - 1)
            throw Error("CREW_FULL", "Все места экипажа заняты.");
        if (target == null) throw Error("SEAT_UNAVAILABLE", "Все места этого приглашения заняты или закрыты.");
        var selected = _seats[target.Seat];
        var occupied = _seats.Values.Select(s => s.Name).Append(LocalName.Id).Concat(_passes.Keys).ToHashSet();
        selected.Name = selected.ReturnName != 0 ? selected.ReturnName : occupied.Contains(envelope.CallsignId) ? Callsign.Choose(occupied).Id : envelope.CallsignId;
        selected.Attempt = answer.Attempt;
        try { await selected.Transport.AcceptAsync(new("answer", target.Sdp)); }
        catch { await RemoveAsync(target.Seat); throw; }
        Changed?.Invoke();
    }

    private async Task AdmitAsync(Seat seat)
    {
        if (seat.Attempt == Guid.Empty) return;
        if (seat.ReturnName != 0) { await SendPacketAsync(seat, new("prove")); return; }
        if (Started || GatheringOriginalCrew) return;
        _passes[seat.Name] = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        await WelcomeAsync(seat);
    }

    private async Task WelcomeAsync(Seat seat)
    {
        seat.Admitted = true;
        _members[seat.Name] = new(seat.Name, false);
        await SendPacketAsync(seat, new("welcome", seat.Name, Text: _passes[seat.Name]));
        CheckpointChanged?.Invoke();
        await PublishRosterAsync();
        await PublishChatAsync(0, $"{Callsign.Get(seat.Name).Name} в экипаже");
        StateChanged?.Invoke("connected");
    }

    private async Task ReceiveAsync(Seat seat, string data)
    {
        if (data.Length > (seat==_uplink ? 16000000 : 24000)) return;
        CrewPacket? packet;
        try { packet = JsonSerializer.Deserialize(data, WireJsonContext.Default.CrewPacket); }
        catch (JsonException) { return; }
        if (packet == null) return;
        if (seat.Admitted && packet.Kind == "ping")
        {
            await SendPacketAsync(seat, new("pong", Id: packet.Id));
            return;
        }
        if (seat.Admitted && packet.Kind == "pong" && seat.Ping != null && packet.Id == seat.Ping)
        {
            seat.Ping = null;
            if (_host && _members.TryGetValue(seat.Name, out var member))
            {
                var elapsed = (int)Math.Clamp(Environment.TickCount64 - seat.SentAt, 0, int.MaxValue);
                if (member.PingMs != elapsed)
                {
                    _members[seat.Name] = member with { PingMs = elapsed };
                    await PublishRosterAsync();
                }
            }
            if (seat.Interrupted)
            {
                seat.Interrupted = false;
                StateChanged?.Invoke("connected");
            }
            return;
        }
        if (_host)
        {
            if (seat.Admitted && packet.Kind == "leave")
            {
                if (!Started && !GatheringOriginalCrew) _passes.Remove(seat.Name);
                await LostAsync(_seats.Single(p => p.Value == seat).Key, seat, new("MEMBER_LEFT", $"{Callsign.Get(seat.Name).Name} покинул экипаж."));
                CheckpointChanged?.Invoke();
                return;
            }
            if (!seat.Admitted && seat.ReturnName != 0 && packet.Kind == "proof")
                await CompleteReturnAsync(seat, packet.Text);
            if (!seat.Admitted) return;
            if (Started && packet.Kind == "regions" && Game != null && packet.Regions is { Length: > 0 } regions &&
                regions.Length <= (Game.State.Supplies.Length + 3) / 4)
                await SendPacketAsync(seat, new("repair", Supplies: Game.State.Supplies.Where(s => regions.Contains(s.Id / 4)).ToArray(), Tick: Game.State.Tick));
            if (Started && packet.Kind == "order" && packet.Order != null && Game != null)
            {
                seat.LastOrderTick = Game.State.Tick;
                Game.Input(seat.Name, packet.Order);
            }
            if (Started && packet.Kind == "dog-name" && packet.DogName is { } dogName && Game is { State.Departed: false } game)
                game.NameDog(seat.Name, dogName);
            if (packet.Kind == "snapshot" && Started && Game != null) await SendPacketAsync(seat, new("world", Frame: Game.State, StartedAt: StartedAt));
            if (packet.Kind == "input") { _members[seat.Name] = _members[seat.Name] with { Gamepad = packet.Gamepad }; await PublishRosterAsync(); }
            if (packet.Kind == "chat" && ChatProtocol.IsValid(packet.Text)) await PublishChatAsync(seat.Name, packet.Text!);
            return;
        }
        if (packet.Kind == "prove" && _returning != null) await SendPacketAsync(seat, new("proof", Text: _returning.Passes[0].Secret));
        if (packet.Kind == "denied") Failed?.Invoke(new("RETURN_DENIED", "Хост отклонил данные возврата."));
        if (packet.Kind == "welcome" && _uplink == null && Callsign.IsValid(packet.Name))
        {
            _guestPass = packet.Text;
            LocalName = Callsign.Get(packet.Name);
            CheckpointChanged?.Invoke();
            _uplink = seat;
            seat.Admitted = true;
            foreach (var id in _seats.Where(p => p.Value != seat).Select(p => p.Key).ToArray()) await RemoveAsync(id);
            StateChanged?.Invoke("connected");
            await ReportInputAsync(_gamepad);
        }
        if (seat != _uplink) return;
        if (packet.Kind == "roster" && packet.Members is { Length: >= 1 and <= 6 } members && members.All(m => m != null && Callsign.IsValid(m.Name)))
        {
            _members.Clear();
            foreach (var member in members) _members[member.Name] = member;
            Changed?.Invoke();
        }
        if (packet.Kind == "chat" && ChatProtocol.IsValid(packet.Text) && packet.Id != null && (packet.Name == 0 || Callsign.IsValid(packet.Name))) Deliver(packet);
        if (packet.Kind == "world" && packet.Frame != null)
        {
            StartedAt = packet.StartedAt ?? StartedAt ?? DateTimeOffset.UtcNow;
            Game = new(packet.Frame);
            Started = true;
            CheckpointChanged?.Invoke();
            Changed?.Invoke();
        }
        if (packet.Kind == "repair" && Game != null && packet.Supplies != null)
        {
            if (Game.State.Tick == packet.Tick) Game.RepairRegions(packet.Supplies);
            else await SendPacketAsync(seat, new("snapshot"));
        }
        if (packet.Kind == "delta" && packet.Delta != null && Game != null)
        {
            var sequential = packet.Delta.Tick == Game.State.Tick + 1;
            if (!Game.Apply(packet.Delta))
            {
                var checks = RailwayGame.Checks(Game.State);
                if (sequential && Game.State.Tick == packet.Delta.Tick && packet.Delta.Checks?.Length == checks.Length)
                    await SendPacketAsync(seat, new("regions", Regions: Enumerable.Range(0, checks.Length).Where(i => checks[i] != packet.Delta.Checks[i]).ToArray()));
                else await SendPacketAsync(seat, new("snapshot"));
            }
            WorldChanged?.Invoke();
            if (packet.Delta.Voyage != null) CheckpointChanged?.Invoke();
        }
    }

    private static ConnectionException Error(string code, string message) => new(code, message);
    private Task SendPacketAsync(Seat seat, CrewPacket packet) => seat.Transport.SendAsync(JsonSerializer.Serialize(packet, WireJsonContext.Default.CrewPacket));
    private async Task BroadcastAsync(CrewPacket packet)
    {
        foreach (var seat in _seats.Values.Where(s => s.Admitted && s.Transport.IsOpen).ToArray())
        {
            try { await SendPacketAsync(seat, packet); }
            catch (ConnectionException failure) { Diagnostic?.Invoke(failure.Code); }
        }
    }
    private Task PublishRosterAsync()
    {
        Changed?.Invoke();
        return BroadcastAsync(new("roster", Members: Members.ToArray()));
    }
    public async Task ReportInputAsync(bool gamepad)
    {
        _gamepad = gamepad;
        if (_host) { _members[LocalName.Id] = new(LocalName.Id, gamepad, 0); await PublishRosterAsync(); }
        else if (_uplink?.Transport.IsOpen == true) await SendPacketAsync(_uplink, new("input", Gamepad: gamepad));
    }
    public Task SendAsync(string text)
    {
        if (!ChatProtocol.IsValid(text)) throw Error("MESSAGE_INVALID", "Введите от 1 до 1000 символов.");
        if (_host) return PublishChatAsync(LocalName.Id, text.Trim());
        if (_uplink == null) throw Error("CHANNEL_NOT_OPEN", "Канал закрыт.");
        return SendPacketAsync(_uplink, new("chat", Text: text.Trim()));
    }
    private Task PublishChatAsync(int name, string text)
    {
        var packet = new CrewPacket("chat", name, Text: text, Id: Guid.NewGuid().ToString());
        Deliver(packet);
        return BroadcastAsync(packet);
    }
    private void Deliver(CrewPacket packet) => MessageReceived?.Invoke(new(packet.Id!, packet.Text!, packet.Name == LocalName.Id, DateTimeOffset.Now, packet.Name == 0 ? "Экипаж" : Callsign.Get(packet.Name).Name));

    public Task StartAsync() => StartAsync(Random.Shared.Next());

    public async Task StartAsync(int seed)
    {
        if (!_host || Started) return;
        if (!CanStart) throw Error("CREW_INCOMPLETE", "Для продолжения нужен весь прежний экипаж.");
        Started = true;
        StartedAt ??= DateTimeOffset.UtcNow;
        foreach (var id in _seats.Where(pair => !pair.Value.Admitted).Select(pair => pair.Key).ToArray()) await RemoveAsync(id);
        if (Game == null)
        {
            foreach (var missing in _passes.Keys.Except(_members.Keys).ToArray()) _passes.Remove(missing);
            Game = new(_members.Keys, seed);
        }
        CheckpointChanged?.Invoke();
        await BroadcastAsync(new("world", Frame: Game.State, StartedAt: StartedAt));
        Changed?.Invoke();
    }

    public async Task ProbeAsync()
    {
        foreach (var pair in _seats.ToArray())
        {
            var seat = pair.Value;
            if (!seat.Admitted) continue;
            var now = Environment.TickCount64;
            if (seat.Ping != null && now - seat.SentAt <= 9000) continue;
            if (seat.Ping != null && !seat.Interrupted)
            {
                seat.Interrupted = true;
                if (_host && _members.TryGetValue(seat.Name, out var member))
                {
                    _members[seat.Name] = member with { PingMs = null };
                    await PublishRosterAsync();
                }
                Failed?.Invoke(new("PEER_UNRESPONSIVE", $"Нет ответа от {Callsign.Get(_host ? seat.Name : RemoteName!.Id).Name}. Ждём восстановления."));
                if (!_host) StateChanged?.Invoke("disconnected");
            }
            seat.Ping = Guid.NewGuid().ToString("N");
            seat.SentAt = now;
            if (seat.Transport.IsOpen)
            {
                try { await SendPacketAsync(seat, new("ping", Id: seat.Ping)); }
                catch (ConnectionException failure) { Diagnostic?.Invoke(failure.Code); }
            }
        }
    }

    private async Task LostAsync(Guid id, Seat seat, ConnectionFailure failure)
    {
        if (!_seats.TryGetValue(id, out var current) || current != seat) return;
        if (_uplink == seat) _uplink = null;
        if (Game is { } game)
            game.Input(seat.Name, new(0, 0, 0, game.State.Life?.Drone.Pilot == seat.Name, false));
        await RemoveAsync(id);
        if (_host && seat.Admitted) { _members.Remove(seat.Name); await PublishRosterAsync(); }
        if (!_host && _seats.Count == 0) StateChanged?.Invoke("failed");
        if (_host || _seats.Count == 0) Failed?.Invoke(failure);
        Changed?.Invoke();
    }
    public async Task CancelPendingAsync(Guid id)
    {
        if (_seats.TryGetValue(id, out var seat) && !seat.Admitted) await RemoveAsync(id);
    }

    private async Task RemoveAsync(Guid id)
    {
        if (_seats.Remove(id, out var seat)) await seat.Transport.DisposeAsync();
    }
    public async Task LeaveAsync()
    {
        if (!_host && _uplink?.Transport.IsOpen == true)
        {
            try { await SendPacketAsync(_uplink, new("leave")); }
            catch (ConnectionException failure) { Diagnostic?.Invoke(failure.Code); }
        }
        await ResetAsync();
    }

    public async Task ResetAsync()
    {
        Route = null;
        _guestPass = null;
        _returning = null;
        _passes.Clear();
        _crew = Guid.Empty;
        _uplink = null;
        _members.Clear();
        _host = Started = false;
        StartedAt = null;
        Game = null;
        RemoteName = null;
        foreach (var id in _seats.Keys.ToArray()) await RemoveAsync(id);
        StateChanged?.Invoke("idle");
    }
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await ResetAsync();
    }
}
