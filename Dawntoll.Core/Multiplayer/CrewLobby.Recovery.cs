using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dawntoll.Core.Multiplayer;

public sealed record ReturnPass(int Name, string Secret);

public sealed record CrewCheckpoint(string Version, Guid Crew, bool Host, int Name, int Captain, bool Shared, int Capacity, bool Started, ReturnPass[] Passes, WorldFrame? World, SignalRoute? Route = null, DateTimeOffset? StartedAt = null)
{
    public const int CurrentFormat = 5;
    public const string UnsupportedMessage = "Эта версия сохранения больше не поддерживается.";

    [System.Text.Json.Serialization.JsonRequired]
    public int Format { get; init; } = CurrentFormat;
    public string ToJson() => JsonSerializer.Serialize(this, WireJsonContext.Default.CrewCheckpoint);

    public static bool Supports(string? version, int format) =>
        format == CurrentFormat && version == SignalCodec.Version;
}

public sealed partial class CrewLobby
{
    private readonly Dictionary<int, string> _passes = [];
    private string? _guestPass;
    private CrewCheckpoint? _returning;
    public Guid Id => _crew;
    public IEnumerable<int> Missing => _host ? _passes.Keys.Where(id => !_members.ContainsKey(id) || _seats.Values.Any(s => s.Name == id && s.Interrupted)).ToArray() : [];
    public event Action? CheckpointChanged;

    public string? Save() => Checkpoint()?.ToJson();

    public CrewCheckpoint? Checkpoint()
    {
        if (!Active || (!_host && _guestPass == null)) return null;
        ReturnPass[] passes = _host ? _passes.Select(p => new ReturnPass(p.Key, p.Value)).ToArray() : [new(LocalName.Id, _guestPass!)];
        return new(SignalCodec.Version, _crew, _host, LocalName.Id, RemoteName?.Id ?? LocalName.Id, Shared, Capacity, Started, passes, Game?.State, Route, StartedAt);
    }

    public static CrewCheckpoint? Load(string? json) => Load(json, out _);

    public static CrewCheckpoint? Load(string? json, out bool unsupported)
    {
        unsupported = false;
        if (json == null || json.Length > 16000000) return null;
        CrewCheckpoint? data;
        try { data = JsonSerializer.Deserialize(json, WireJsonContext.Default.CrewCheckpoint); }
        catch (JsonException)
        {
            try
            {
                if (JsonNode.Parse(json) is not JsonObject node) return null;
                if (node["version"] is not JsonValue version || !version.TryGetValue<string>(out var savedVersion)) return null;
                if (node["format"] is not JsonValue format ||
                    !format.TryGetValue<int>(out var savedFormat) || !CrewCheckpoint.Supports(savedVersion, savedFormat))
                {
                    unsupported = true;
                    return null;
                }
                if (!node.Remove("world")) return null;
                data = node.Deserialize(WireJsonContext.Default.CrewCheckpoint);
                if (data == null || data.Host) return null;
            }
            catch (JsonException) { return null; }
        }
        if (data == null) return null;
        if (!CrewCheckpoint.Supports(data.Version, data.Format))
        {
            unsupported = true;
            return null;
        }
        if (data.Crew == Guid.Empty || !Callsign.IsValid(data.Name) || !Callsign.IsValid(data.Captain)
            || data.Capacity is < 1 or > 6 || data.Passes == null || data.Passes.Length >= data.Capacity
            || data.Passes.Any(p => p == null || !Callsign.IsValid(p.Name) || p.Secret?.Length != 64)
            || data.Passes.Select(p => p.Name).Distinct().Count() != data.Passes.Length
            || (data.Capacity == 1 && (!data.Host || data.Shared || data.Route != null || data.World == null))
            || (!data.Host && (data.Passes.Length != 1 || data.Passes[0].Name != data.Name))) return null;
        if (data.World != null && (!ValidCheckpoint(data.World) || !ValidCrew(data, data.World)))
            return data.Host ? null : data with { World = null };
        return data;
    }

    private static bool ValidCrew(CrewCheckpoint data, WorldFrame frame)
    {
        var names = frame.Players.Select(p => p.Id).ToHashSet();
        if (names.Count > data.Capacity || !names.Contains(data.Name) || !names.Contains(data.Captain)) return false;
        return !data.Host || names.SetEquals(data.Passes.Select(p => p.Name).Append(data.Name));
    }

    private static bool ValidCheckpoint(WorldFrame frame) =>
        frame.Layout is >= 0 and <= ValleyMap.CurrentLayout && frame.Tick >= 0 && frame.Voyage.Leg is >= 0 and < Simulation.Voyages.Voyage.MaximumLevel
        && frame.Repaired >= 0 && frame.Repaired <= frame.Voyage.RequiredParts
        && (frame.Bodies != null && frame.Bodies.Select((body, i) => RailwayGame.ValidBody(body) && body.Id == i && body.Born <= frame.Tick).All(valid => valid))
        && frame.Players is { Length: >= 1 and <= 6 } && frame.Players.All(p => p != null && Callsign.IsValid(p.Id) &&
            (p.DressingReadyTick == 0 || p.Health is > 0 and < 3 && p.DressingReadyTick > frame.Tick &&
                p.DressingReadyTick <= frame.Tick + RailwayGame.DressingTicks && frame.Supplies?.Any(s => s.Carrier == p.Id && s.Kind == ItemKind.Dressing) == true))
        && frame.Life != null && ValleyLife.Valid(frame.Life, frame.Players, frame.Tick)
        && frame.Players.Select(p => p.Id).Distinct().Count() == frame.Players.Length
        && frame.Supplies is not null && frame.Supplies.Length == WorldInventory.ExpectedItemCount(frame.Layout)
        && frame.Supplies.All(s => s != null && s.Id >= 0 && s.Id < frame.Supplies.Length
            && Enum.IsDefined(s.Kind) && (s.Id is >= WorldInventory.RackItemCount and < WorldInventory.FirstCandle) == (s.Kind == ItemKind.WallSection)
            && (s.Id is >= WorldInventory.FirstCandle and < WorldInventory.FirstMeat) == (s.Kind == ItemKind.Candle)
            && (s.Id is >= WorldInventory.FirstMeat and < WorldInventory.ItemCount) == (s.Kind == ItemKind.Meat)
            && (s.Id < WorldInventory.ItemCount ? s.Kind < ItemKind.Hammer : WorldInventory.NewItemKind(s.Id) == s.Kind)
            && (frame.Layout < ValleyMap.DefenseLayoutVersion || s.Kind != ItemKind.WallSection || !s.Available && s.Carrier == 0 && s.FittedAt == 0 && s.Flight == null)
            && (s.NoiseTick == 0 || s.Kind == ItemKind.ScrapMetal && s.NoiseTick > 0 && s.NoiseTick <= frame.Tick && s.Available && !s.Stowed && s.Flight == null)
            && (s.Kind == ItemKind.Meat ? s.Quantity is >= 0 and <= ValleyLife.MaxRations &&
                (s.Quantity > 0 ? s.Available || s.Carrier != 0 : !s.Available && s.Carrier == 0 && s.Flight == null) : s.Quantity == 0)
            && s.Dirt is >= 0 and <= WorldInventory.MaxDirt && (s.Dirt == 0 || s.Kind is ItemKind.Wrench or ItemKind.Bat or ItemKind.WireBat)
            && (s.FittedAt == 0 || s.Kind == ItemKind.WallSection && s.FittedAt > 0 && s.FittedAt <= frame.Tick && !s.Available && s.Carrier == 0 && s.Flight == null)
            && (!s.Stowed || s.Available && s.Carrier == 0 && s.Flight == null) && (s.Carrier == 0 || !s.Available && frame.Players.Any(p => p.Id == s.Carrier)))
        && frame.Supplies.Where(s => s.Carrier != 0).GroupBy(s => s.Carrier).All(group => group.Count() == 1)
        && frame.Supplies.Select(s => s.Id).Distinct().Count() == frame.Supplies.Length
        && frame.Walkers is { Length: > 0 and <= RailwayGame.WalkerCount } && frame.Walkers.All(w => w != null && w.HitTick >= 0 && w.HitTick <= frame.Tick && w.PushX is >= -42 and <= 42 && w.PushZ is >= -42 and <= 42 && w.Id is >= 0 and < RailwayGame.WalkerCount)
        && frame.Walkers.Select(w => w.Id).Distinct().Count() == frame.Walkers.Length
        && DefenseState.Valid(frame.Defense, frame.Layout, frame.Tick, frame.Players, frame.Supplies)
        && (frame.Layout < ValleyMap.DefenseLayoutVersion
            ? (frame.Cannons == null || frame.Cannons.Length == 0) && frame.Players.All(p => p.Roof == null)
                && frame.Walkers.All(w => w.Roof == null && w.Lift == 0) && frame.Supplies.All(s => s.RoofSurface == 0)
            : RoofDefense.Valid(new(frame.Seed, frame.Layout), frame.Cannons, frame.Players, frame.Walkers, frame.Tick, frame.Supplies));

    public void RestoreHost(CrewCheckpoint data)
    {
        if (data.World?.Voyage.Phase == Simulation.Voyages.VoyagePhase.Lost)
            throw Error("VOYAGE_LOST", "Рейс окончен. Начните новый рейс.");
        if (!data.Host || Active || (data.Started && data.World == null)) throw Error("CHECKPOINT_INVALID", "Сохранение хоста недоступно.");
        LocalName = Callsign.Get(data.Name);
        CreateLocal(data.Capacity, data.Shared);
        Route = data.Route;
        _crew = data.Crew;
        foreach (var pass in data.Passes) _passes.Add(pass.Name, pass.Secret);
        Started = Solo && data.World != null;
        StartedAt = data.StartedAt ?? (data.World != null ? DateTimeOffset.UtcNow : null);
        if (data.World != null) Game = new(data.World);
        Changed?.Invoke();
    }

    public async Task<string> ReturnInviteAsync(int name, Guid? peer = null)
    {
        if (!_host || !_passes.ContainsKey(name)) throw Error("RETURN_UNKNOWN", "Место участника не найдено.");
        if (peer == null)
            foreach (var key in _seats.Where(p => p.Value.ReturnName == name && !p.Value.Admitted).Select(p => p.Key).ToArray()) await RemoveAsync(key);
        var id = peer ?? Guid.NewGuid();
        var seat = Add(id);
        seat.ReturnName = name;
        try
        {
            var offer = await seat.Transport.OfferAsync();
            return Encode("offer", new(Shared, Capacity, Guid.Empty, [new(id, offer.Sdp)], name));
        }
        catch { await RemoveAsync(id); throw; }
    }

    private async Task CompleteReturnAsync(Seat seat, string? secret)
    {
        if (!_passes.TryGetValue(seat.ReturnName, out var saved) || secret != saved)
        {
            await SendPacketAsync(seat, new("denied"));
            await RemoveAsync(_seats.Single(p => p.Value == seat).Key);
            return;
        }
        foreach (var old in _seats.Where(p => p.Value != seat && p.Value.Name == seat.ReturnName).Select(p => p.Key).ToArray()) await RemoveAsync(old);
        await WelcomeAsync(seat);
        if (Started && Game != null) await SendPacketAsync(seat, new("world", Frame: Game.State, StartedAt: StartedAt));
    }
}
