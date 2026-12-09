using System.Text.Json;

namespace Dawntoll.Core;

public sealed record ReturnPass(int Name, string Secret);
public sealed record CrewCheckpoint(string Version, Guid Crew, bool Host, int Name, int Captain, bool Shared, int Capacity, bool Started, ReturnPass[] Passes, WorldFrame? World);

public sealed partial class CrewLobby
{
    private readonly Dictionary<int, string> _passes = [];
    private string? _guestPass;
    private CrewCheckpoint? _returning;
    public Guid Id => _crew;
    public IEnumerable<int> Missing => _host ? _passes.Keys.Where(id => !_members.ContainsKey(id) || _seats.Values.Any(s => s.Name == id && s.Interrupted)).ToArray() : [];
    public event Action? CheckpointChanged;

    public string? Save()
    {
        if (!Active || (!_host && _guestPass == null)) return null;
        ReturnPass[] passes = _host ? _passes.Select(p => new ReturnPass(p.Key, p.Value)).ToArray() : [new(LocalName.Id, _guestPass!)];
        var checkpoint = new CrewCheckpoint(SignalCodec.Version, _crew, _host, LocalName.Id, RemoteName?.Id ?? LocalName.Id, Shared, Capacity, Started, passes, Game?.State);
        return JsonSerializer.Serialize(checkpoint, WireJsonContext.Default.CrewCheckpoint);
    }

    public static CrewCheckpoint? Load(string? json)
    {
        if (json == null || json.Length > 250000) return null;
        CrewCheckpoint? data;
        try { data = JsonSerializer.Deserialize(json, WireJsonContext.Default.CrewCheckpoint); }
        catch (JsonException) { return null; }
        if (data == null || data.Version != SignalCodec.Version || data.Crew == Guid.Empty || !Callsign.IsValid(data.Name) || !Callsign.IsValid(data.Captain)
            || data.Capacity is < 2 or > 6 || data.Passes == null || data.Passes.Length >= data.Capacity
            || data.Passes.Any(p => p == null || !Callsign.IsValid(p.Name) || p.Secret?.Length != 64)
            || data.Passes.Select(p => p.Name).Distinct().Count() != data.Passes.Length
            || (!data.Host && (data.Passes.Length != 1 || data.Passes[0].Name != data.Name))) return null;
        return data;
    }

    public void RestoreHost(CrewCheckpoint data)
    {
        if (!data.Host || Active || (data.Started && data.World == null)) throw Error("CHECKPOINT_INVALID", "Сохранение хоста недоступно.");
        LocalName = Callsign.Get(data.Name);
        Create(data.Capacity, data.Shared);
        _crew = data.Crew;
        foreach (var pass in data.Passes) _passes.Add(pass.Name, pass.Secret);
        Started = data.Started;
        if (data.World != null) Game = new(data.World);
        Changed?.Invoke();
    }

    public async Task<string> ReturnInviteAsync(int name)
    {
        if (!_host || !_passes.ContainsKey(name)) throw Error("RETURN_UNKNOWN", "Место участника не найдено.");
        foreach (var key in _seats.Where(p => p.Value.ReturnName == name).Select(p => p.Key).ToArray()) await RemoveAsync(key);
        var id = Guid.NewGuid();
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
        if (Game != null) await SendPacketAsync(seat, new("world", Frame: Game.State));
    }
}
