using Dawntoll.Core.Simulation;
namespace Dawntoll.Core.Multiplayer;

public sealed partial class CrewLobby
{
    public RailwayGame? Game { get; private set; }
    public event Action? WorldChanged;

    public Task OrderAsync(PlayerOrder order)
    {
        if (!Started || Game == null || Game.State.Departed) return Task.CompletedTask;
        if (_host) Game.Input(LocalName.Id, order);
        else if (_uplink?.Transport.IsOpen == true) return SendPacketAsync(_uplink, new("order", Order: order));
        return Task.CompletedTask;
    }

    public async Task TickAsync()
    {
        if (!_host || !Started || Game == null || Game.State.Departed) return;
        foreach (var seat in _seats.Values.Where(s => s.Admitted && Game.State.Tick - s.LastOrderTick == 16))
        {
            var player = Game.State.Players.FirstOrDefault(p => p.Id == seat.Name);
            if (player != null) Game.Input(seat.Name, new(0, 0, player.Heading, false, false));
        }
        var delta = Game.Step();
        await BroadcastAsync(new("delta", Delta: delta));
        WorldChanged?.Invoke();
    }
}
