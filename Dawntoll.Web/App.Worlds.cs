using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Microsoft.JSInterop;

namespace Dawntoll.Web;

public sealed record WorldEntry(string Key, Guid Crew, int Name, bool Host, bool Solo, DateTimeOffset StartedAt, int Tick, int[] Players, string? Version = null, int Format = 0, bool Lost = false)
{
    public bool CanResume => !Lost && CrewCheckpoint.Supports(Version, Format);

    public static WorldEntry From(CrewCheckpoint data, WorldFrame frame, DateTimeOffset startedAt)
    {
        var solo = data.Capacity == 1;
        var key = solo ? "solo" : data.Host ? $"{data.Crew}:host" : $"{data.Crew}:guest:{data.Name}";
        return new(key, data.Crew, data.Name, data.Host, solo, startedAt, frame.Tick, frame.Players.Select(p => p.Id).ToArray(), data.Version, data.Format, frame.Voyage.Phase == Core.Simulation.Voyages.VoyagePhase.Lost);
    }
}

public partial class App
{
    private int _previewSeed = Random.Shared.Next();
    private WorldEntry[] _worlds = [];
    private bool _ready;
    private bool _replaceSolo;
    private WorldEntry? SoloWorld => _worlds.FirstOrDefault(w => w.Solo);

    private static string StartDate(WorldEntry entry) => entry.StartedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    private static string Names(IEnumerable<int> players) => string.Join(", ", players.Select(id => Callsign.Get(id).Name));

    private async Task RefreshWorldsAsync()
    {
        _worlds = (await (await Browser.ModuleAsync()).InvokeAsync<WorldEntry[]>("listWorlds"))
            .OrderByDescending(w => w.StartedAt).ToArray();
    }

    private async Task<CrewCheckpoint?> ReadWorldAsync(WorldEntry entry)
    {
        var json = await (await Browser.ModuleAsync()).InvokeAsync<string?>("readWorld", entry.Key);
        var data = CrewLobby.Load(json, out var unsupported);
        if (data?.World?.Voyage.Phase == Core.Simulation.Voyages.VoyagePhase.Lost)
            throw new ConnectionException("VOYAGE_LOST", "Рейс окончен. Начните новый рейс.");
        if (unsupported) throw new ConnectionException("SAVE_VERSION", CrewCheckpoint.UnsupportedMessage + " Начните новый рейс.");
        return data;
    }

    private async Task OpenWorldAsync(WorldEntry entry)
    {
        if (Busy || Session.Active) return;
        Busy = true;
        try
        {
            _saved = await ReadWorldAsync(entry) ?? throw new ConnectionException("SAVE_INVALID", "Не удалось прочитать сохранение.");
            _replaceSolo = false;
            await ResumeAsync();
        }
        catch (Exception error) { SetNotice(FormatError(error), true); }
        finally { Busy = false; }
    }

    private Task StartGameAsync() => RunAsync(async () =>
    {
        await Session.StartAsync(_previewSeed);
        if (!NoticeError) SetNotice("");
    });

    private async Task StartSoloAsync()
    {
        if (Busy || Session.Active) return;
        if (SoloWorld != null && !_replaceSolo) { _replaceSolo = true; return; }
        Busy = true;
        try
        {
            _previousSolo = SoloWorld?.Crew.ToString();
            _replaceSolo = false;
            HostRole = true;
            SetNotice("");
            await Session.StartSoloAsync(_previewSeed);
            if (!await SaveAsync())
            {
                await Session.ResetAsync();
                await RefreshWorldsAsync();
                return;
            }
            ShowReset = true;
        }
        catch (Exception error) { SetNotice(FormatError(error), true); }
        finally { Busy = false; }
    }

    private string? _previousSolo;

    private async Task<CrewCheckpoint?> GuestCheckpointAsync(Guid crew, int name = 0)
    {
        if (_saved is { Host: false } && _saved.Crew == crew && (name == 0 || _saved.Name == name)) return _saved;
        var matches = _worlds.Where(w => w.Crew == crew && !w.Host && (name == 0 || w.Name == name)).ToArray();
        if (matches.Length > 1) throw new ConnectionException("CHOOSE_MEMBER", "Выберите свой позывной в списке сетевых рейсов.");
        var entry = matches.SingleOrDefault();
        return entry == null ? null : await ReadWorldAsync(entry);
    }
}
