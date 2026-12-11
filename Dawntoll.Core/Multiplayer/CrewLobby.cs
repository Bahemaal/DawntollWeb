using Dawntoll.Core.Simulation.Game;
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
}
