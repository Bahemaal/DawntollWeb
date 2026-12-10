using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dawntoll.Core.Multiplayer;

public sealed record ReturnPass(int Name, string Secret);
public sealed record CrewCheckpoint(string Version, Guid Crew, bool Host, int Name, int Captain, bool Shared, int Capacity, bool Started, ReturnPass[] Passes, WorldFrame? World, SignalRoute? Route = null, DateTimeOffset? StartedAt = null)
{
    public string ToJson() => JsonSerializer.Serialize(this, WireJsonContext.Default.CrewCheckpoint);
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

    public static CrewCheckpoint? Load(string? json)
    {
        if (json == null || json.Length > 16000000) return null;
        CrewCheckpoint? data;
        try { data = JsonSerializer.Deserialize(json, WireJsonContext.Default.CrewCheckpoint); }
        catch (JsonException)
        {
            try
            {
                if (JsonNode.Parse(json) is not JsonObject node || !node.Remove("world")) return null;
                data = node.Deserialize(WireJsonContext.Default.CrewCheckpoint);
                if (data == null || data.Host) return null;
            }
            catch (JsonException) { return null; }
        }
        if (data == null || (data.Version != SignalCodec.Version && data.Version is not ("0.1.2" or "0.1.3" or "0.1.4" or "0.1.5" or "0.1.6" or "0.1.7" or "0.1.8" or "0.1.9" or "0.1.10")) || data.Crew == Guid.Empty || !Callsign.IsValid(data.Name) || !Callsign.IsValid(data.Captain)
            || data.Capacity is < 1 or > 6 || data.Passes == null || data.Passes.Length >= data.Capacity
            || data.Passes.Any(p => p == null || !Callsign.IsValid(p.Name) || p.Secret?.Length != 64)
            || data.Passes.Select(p => p.Name).Distinct().Count() != data.Passes.Length
            || (data.Capacity == 1 && (!data.Host || data.Shared || data.Route != null || data.World == null))
            || (!data.Host && (data.Passes.Length != 1 || data.Passes[0].Name != data.Name))) return null;
        if (data.Version is "0.1.4" or "0.1.10" && data.World is { Supplies: { } items } && items.Length <= WorldInventory.FirstMeat)
        {
            var bat = Array.FindIndex(items, item => item is { Id: 11, Kind: ItemKind.Meat });
            if (bat >= 0) items[bat] = items[bat] with { Kind = ItemKind.Bat };
        }
        var legacyWorld = data.Version != SignalCodec.Version || data.World?.Bodies == null
            || data.Version == "0.1.3" && data.World.Supplies?.Length == WorldInventory.PartCount
            || data.Version == "0.1.5" && data.World.Supplies?.Length == WorldInventory.RackItemCount;
        if (data.World != null && (!ValidCheckpoint(data.World, legacyWorld) || !ValidCrew(data, data.World)))
        {
            if (data.Host) return null;
            data = data with { World = null };
        }
        if (data.Version == "0.1.2" && data.World is { } legacy)
        {
            var seed = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.Crew.ToByteArray());
            var map = new ValleyMap(seed,legacy.Layout);
            GroundPoint Place(GroundPoint point)
            {
                if (map.CanStand(point)) return point;
                for (var radius = 30; radius <= 180; radius += 30)
                    for (var angle = 0; angle < 8; angle++)
                    {
                        var nearby = point.Offset(radius * Math.Sin(angle * Math.PI / 4), radius * Math.Cos(angle * Math.PI / 4));
                        if (map.CanStand(nearby)) return nearby;
                    }
                return RailwayGame.Train;
            }
            data = data with { Version = SignalCodec.Version, World = legacy with { Seed = seed,
                Players = legacy.Players.Select(p => p with { Position = Place(p.Position) }).ToArray(),
                Walkers = legacy.Walkers.Select(w => w with { Position = Place(w.Position) }).ToArray() } };
        }
        if (data.World is { Supplies.Length: WorldInventory.PartCount } old)
            data = data with { Version = SignalCodec.Version, World = WorldInventory.Migrate(old) };
        if (data.World is { Supplies.Length: WorldInventory.RackItemCount } prior)
        {
            var fresh = new RailwayGame([],prior.Seed,prior.Layout).State;
            data = data with { World = prior with {
                Supplies = [..prior.Supplies,..fresh.Supplies.Where(s=>s.Kind==ItemKind.WallSection)],
                Walkers = [..prior.Walkers,..fresh.Walkers.Where(w=>prior.Walkers.All(old=>old.Id!=w.Id))]
            } };
        }
        if (data.World is { Supplies.Length: WorldInventory.FirstCandle } unlit)
            data = data with { World = unlit with { Supplies = [..unlit.Supplies,..WorldInventory.Candles(new(unlit.Seed,unlit.Layout))] } };
        if (data.World is { } supplies) data = data with { World = WorldInventory.UpgradeMeat(supplies) };
        return data with { Version=SignalCodec.Version };
    }

    private static bool ValidCrew(CrewCheckpoint data, WorldFrame frame)
    {
        var names = frame.Players.Select(p => p.Id).ToHashSet();
        if (names.Count > data.Capacity || !names.Contains(data.Name) || !names.Contains(data.Captain)) return false;
        return !data.Host || names.SetEquals(data.Passes.Select(p => p.Name).Append(data.Name));
    }

    private static bool ValidCheckpoint(WorldFrame frame, bool legacy) =>
        frame.Layout is >= 0 and <= ValleyMap.CurrentLayout && frame.Tick >= 0 && frame.Repaired is >= 0 and <= RailwayGame.RepairCost
        && (frame.Bodies==null || frame.Bodies.Select((body,i)=>RailwayGame.ValidBody(body) && body.Id==i && body.Born<=frame.Tick).All(valid=>valid))
        && frame.Players is { Length: >= 1 and <= 6 } && frame.Players.All(p => p != null && Callsign.IsValid(p.Id)
            && p.LegacyRations is >= 0 and <= ValleyLife.MaxRations && (frame.Supplies?.Length != WorldInventory.ItemCount || p.LegacyRations == 0))
        && (frame.Life == null || ValleyLife.Valid(frame.Life, frame.Players, frame.Tick, legacy))
        && frame.Players.Select(p => p.Id).Distinct().Count() == frame.Players.Length
        && frame.Supplies != null && (frame.Supplies.Length is WorldInventory.ItemCount or WorldInventory.FirstCandle or WorldInventory.FirstMeat
            || legacy && frame.Supplies.Length is WorldInventory.PartCount or WorldInventory.RackItemCount)
        && frame.Supplies.All(s => s != null && s.Id >= 0 && s.Id < frame.Supplies.Length
            && Enum.IsDefined(s.Kind) && (s.Id is >= WorldInventory.RackItemCount and < WorldInventory.FirstCandle)==(s.Kind==ItemKind.WallSection)
            && (s.Id is >= WorldInventory.FirstCandle and < WorldInventory.FirstMeat)==(s.Kind==ItemKind.Candle)
            && (s.Id>=WorldInventory.FirstMeat)==(s.Kind==ItemKind.Meat)
            && (s.Kind==ItemKind.Meat ? s.Quantity is >= 0 and <= ValleyLife.MaxRations &&
                (s.Quantity > 0 ? s.Available || s.Carrier != 0 : !s.Available && s.Carrier == 0 && s.Flight == null) : s.Quantity==0)
            && s.Dirt is >= 0 and <= WorldInventory.MaxDirt && (s.Dirt == 0 || s.Kind is ItemKind.Wrench or ItemKind.Bat or ItemKind.WireBat)
            && (s.FittedAt==0 || s.Kind==ItemKind.WallSection && s.FittedAt>0 && s.FittedAt<=frame.Tick && !s.Available && s.Carrier==0 && s.Flight==null)
            && (!s.Stowed || s.Available && s.Carrier == 0 && s.Flight == null) && (s.Carrier == 0 || !s.Available && frame.Players.Any(p => p.Id == s.Carrier)))
        && frame.Supplies.Where(s => s.Carrier != 0).GroupBy(s => s.Carrier).All(group => group.Count() == 1)
        && frame.Supplies.Select(s => s.Id).Distinct().Count() == frame.Supplies.Length
        && frame.Walkers is { Length: > 0 and <= RailwayGame.WalkerCount } && frame.Walkers.All(w => w != null && w.HitTick >= 0 && w.HitTick <= frame.Tick && w.PushX is >= -42 and <= 42 && w.PushZ is >= -42 and <= 42 && w.Id is >= 0 and < RailwayGame.WalkerCount)
        && frame.Walkers.Select(w => w.Id).Distinct().Count() == frame.Walkers.Length;

    public void RestoreHost(CrewCheckpoint data)
    {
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
