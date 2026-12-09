namespace Dawntoll.Core;

public sealed partial class CrewLobby
{
    public RailwayGame? Game { get; private set; }
    public event Action? WorldChanged;

    public Task OrderAsync(PlayerOrder order)
    {
        if (Game == null || Game.State.Departed) return Task.CompletedTask;
        if (_host) Game.Input(LocalName.Id, order);
        else if (_uplink?.Transport.IsOpen == true) return SendPacketAsync(_uplink, new("order", Order: order));
        return Task.CompletedTask;
    }

    public async Task TickAsync()
    {
        if (!_host || Game == null || Game.State.Departed) return;
        var delta = Game.Step();
        await BroadcastAsync(new("delta", Delta: delta));
        WorldChanged?.Invoke();
    }
}
