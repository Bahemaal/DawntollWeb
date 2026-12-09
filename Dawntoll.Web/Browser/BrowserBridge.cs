using Microsoft.JSInterop;

namespace Dawntoll.Web.Browser;

public sealed class BrowserBridge(IJSRuntime runtime) : IAsyncDisposable
{
    private Task<IJSObjectReference>? _module;
    public Task<IJSObjectReference> ModuleAsync() => _module ??= runtime.InvokeAsync<IJSObjectReference>("import", "./browser.js").AsTask();

    public async ValueTask DisposeAsync()
    {
        if (_module is { IsCompletedSuccessfully: true }) await (await _module).DisposeAsync();
    }
}
