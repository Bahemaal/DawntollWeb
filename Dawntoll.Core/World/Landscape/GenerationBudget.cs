using System.Diagnostics;

namespace Dawntoll.Core.World.Landscape;

public static class GenerationBudget
{
    public static async Task RunAsync(IEnumerable<int> portions, CancellationToken cancel)
    {
        var clock = Stopwatch.StartNew();
        foreach (var portion in portions)
        {
            cancel.ThrowIfCancellationRequested();
            if (clock.Elapsed.TotalMilliseconds < 3) continue;
            await Task.Delay(1, cancel);
            clock.Restart();
        }
    }
}
