using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Web.Browser;
using Dawntoll.Web.Signaling;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Dawntoll.Web;

public partial class App
{
    private void SetNotice(string text, bool error = false) { Notice = text; NoticeError = error; }
    private static string FormatError(Exception error) => error is ConnectionException connection ? connection.ToString() : error is OperationCanceledException or ObjectDisposedException ? "Сессия закрыта. Создайте новое приглашение. [SESSION_CANCELLED]" : $"Ошибка приложения: {error.GetType().Name}. {error.Message}";
    private void AddDiagnostic(string detail)
    {
        _diagnostics.Enqueue($"{DateTimeOffset.Now:HH:mm:ss} {detail}");
        if (_diagnostics.Count > 60) _diagnostics.Dequeue();
    }

    private void OnDiagnostic(string detail) => _ = InvokeAsync(() => { if (_disposed) return; AddDiagnostic(detail); StateHasChanged(); });
    private void OnFailure(ConnectionFailure failure) => _ = InvokeAsync(() => { if (_disposed) return; SetNotice($"{failure.Message} [{failure.Code}]", true); ShowReset = true; StateHasChanged(); });
    private void OnCrewChanged() => _ = InvokeAsync(() =>
    {
        if (HostRole && Session.Active && Session.Members.Count() == 1) Phase = "waiting";
        StateHasChanged();
    });

    [JSInvokable]
    public async Task OnInputChanged(bool gamepad)
    {
        LocalGamepad = gamepad;
        StateHasChanged();
        await ReportInputAsync();
    }

    private async Task ReportInputAsync()
    {
        try { await Session.ReportInputAsync(LocalGamepad); }
        catch (Exception error) { AddDiagnostic(FormatError(error)); }
    }

    private void OnState(string state) => _ = InvokeAsync(() =>
    {
        if (_disposed) return;
        Phase = state;

        if (Connected) { ShowExchange = _rendezvous == null && HostRole && Session.CanAccept; ShowOutput = HostRole && (_rendezvous != null || Session.Shared && Session.CanAccept); SetNotice(""); }
        if (state == "disconnected") SetNotice("Связь прервана. Ожидаем восстановления канала.");
        if (state == "closed") SetNotice("Браузер закрыл соединение. Для нового соединения сбросьте сессию.");
        StateHasChanged();
    });
    private void OnMessage(ChatMessage message) => _ = InvokeAsync(() =>
    {
        if (_disposed) return;
        Messages.Add(message);
        if (Messages.Count > 200) Messages.RemoveAt(0);
        _scrollMessages = true;
        StateHasChanged();
    });

    private async Task RunAsync(Func<Task> action)
    {
        if (Busy || !Supported) return;
        Busy = true;
        SetNotice("Подготавливаем соединение...");
        try { await action(); }
        catch (Exception error)
        {
            SetNotice(FormatError(error), true);
            AddDiagnostic($"operation-error: {(error as ConnectionException)?.Code ?? error.GetType().Name}");
            ShowReset = true;
        }
        finally
        {
            Busy = false;
            if (_pendingLocation != null)
            {
                var pending = _pendingLocation;
                _pendingLocation = null;
                await ImportAsync(pending);
            }
        }
    }

    private async Task SelectRoleAsync(bool host, bool preserveChat = false)
    {
        await Session.ResetAsync();
        HostRole = host;

        ShowExchange = !host;
        ShowOutput = false;
        ShowReset = false;
        SignalInput = SignalOutput = SignalFeedback = MessageText = "";
        SignalValid = InputInvalid = false;
        _diagnostics.Clear();
        if (!preserveChat) Messages.Clear();
        SetNotice("");
    }

    private void ValidateInput()
    {
        SignalValid = InputInvalid = false;
        SignalFeedback = "";
        if (string.IsNullOrWhiteSpace(SignalInput)) return;
        try
        {
            CrewLobby.Read(SignalCodec.Decode(SignalInput, HostRole ? "answer" : "offer"));
            SignalValid = true;
            SignalFeedback = HostRole ? "Это ответ гостя. Можно принять." : "Это приглашение хоста. Можно создать ответ.";
        }
        catch (ConnectionException error) { InputInvalid = true; SignalFeedback = error.ToString(); }
    }

    private void ShowLink(string token)
    {
        SignalOutput = SignalCodec.Link(token, Navigation.Uri);
        ShowOutput = ShowReset = true;
    }

    private Task HostAsync() => RunAsync(async () =>
    {
        if (!Session.Active)
        {
            var route = UseServer ? SignalRoute.Create(ServerAddress, SecurePage) : null;
            Session.Create(Capacity, route == null && Shared);
            Session.Route = route;
            if (route != null)
            {
                StartRendezvous(route, Session.Id, Session.LocalName.Id, null);
                await SaveAsync();
                return;
            }
            await SaveAsync();
        }
        ShowLink(await Session.InviteAsync());
        if (!Connected) Phase = "waiting";
        ShowExchange = true;
        SetNotice("Приглашение готово. Ждём ответ попутчика.");
    });

    private async Task CreateAnswerAsync(string input)
    {
        ShowLink(await Session.JoinAsync(input, _saved));
        _returnPrompt = false;
        Phase = "connecting";
        ShowExchange = false;
        SetNotice("Ответ готов. Отправьте его хосту и оставьте эту вкладку открытой.");
    }

    private Task ApplyAsync() => RunAsync(async () =>
    {
        if (HostRole)
        {
            await Session.AcceptAsync(SignalInput);
            SignalInput = "";
            ValidateInput();
            ShowExchange = Session.CanAccept;
            ShowOutput = Shared && Session.CanAccept;
            if (!Connected) SetNotice("Ответ принят. Устанавливаем прямое соединение...");
        }
        else await CreateAnswerAsync(SignalInput);
    });

    private async Task CopyAsync()
    {
        try { await (await Browser.ModuleAsync()).InvokeVoidAsync("copy", SignalOutput); SetNotice("Ссылка скопирована."); }
        catch (JSException) { await (await Browser.ModuleAsync()).InvokeVoidAsync("select", OutputElement); SetNotice("Скопируйте выделенную ссылку вручную."); }
    }

    private async Task SendAsync()
    {
        if (Sending) return;
        Sending = true;
        try { await Session.SendAsync(MessageText); MessageText = ""; }
        catch (Exception error) { SetNotice(FormatError(error), true); }
        finally { Sending = false; }
    }

    [JSInvokable]
    public Task OnWake() => Session.ProbeAsync();

    [JSInvokable]
    public Task OnLocationChanged(string location) => InvokeAsync(async () => { await ImportAsync(location); StateHasChanged(); });

    private async Task ImportAsync(string location)
    {
        if (Busy) { _pendingLocation = location; return; }
        if (!Uri.TryCreate(location, UriKind.Absolute, out var address)) { SetNotice("Введите полную ссылку для возврата.", true); return; }
        if (address.Fragment.Length == 0) return;
        try
        {
            var signal = SignalCodec.Decode(location);
            if (signal.Type == "answer")
            {
                await (await Browser.ModuleAsync()).InvokeVoidAsync("clearFragment");
                if (HostRole && Session.CanAccept) { SignalInput = location; ValidateInput(); SetNotice("Получен ответ гостя. Нажмите «Подключить гостя»."); }
                else SetNotice("Это ответ гостя (#answer=). Вставьте его в исходную вкладку хоста. Новая вкладка не восстанавливает сессию.", true);
                return;
            }
            var route = SignalRoute.From(signal, SecurePage);
            if (route != null)
            {
                if (Session.Active && HostRole) throw new ConnectionException("SESSION_NOT_GUEST", "Приглашение открывают в гостевой вкладке.");
                await StopRendezvousAsync();
                await SelectRoleAsync(false);
                var crew = Guid.Parse(signal.SessionId);
                var prior = await GuestCheckpointAsync(crew);
                var saved = prior?.Route == route ? prior : null;
                if (_saved is { Host: true } && _saved.Crew == crew && _saved.Route?.Room == route.Room)
                {
                    await ResumeAsync();
                    return;
                }
                StartRendezvous(route, crew, signal.CallsignId, saved);
                return;
            }
            if (_rendezvous != null) throw new ConnectionException("SIGNAL_MODE", "Этот экипаж использует сервер подключения.");
            await (await Browser.ModuleAsync()).InvokeVoidAsync("clearFragment");
            var incoming = CrewLobby.Read(signal);
            if (Session.Active && HostRole) { SetNotice("Это приглашение хоста. Здесь нужен ответ гостя (#answer=).", true); return; }
            if (_returnPrompt && (incoming.ReturnName == 0 || _saved?.Crew.ToString() != signal.SessionId))
            {
                SetNotice("Нужно приглашение для возврата в прежний экипаж.", true);
                return;
            }
            await SelectRoleAsync(false, incoming.ReturnName != 0 && signal.SessionId == Session.Id.ToString());
            SignalInput = location;
            ValidateInput();
            if (incoming.ReturnName != 0) _saved = await GuestCheckpointAsync(Guid.Parse(signal.SessionId), incoming.ReturnName);
            await RunAsync(() => CreateAnswerAsync(location));
        }
        catch (Exception error) { SetNotice(FormatError(error), true); }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        await StopRendezvousAsync();
        _stop.Cancel();
        if (_maintenance != null) await _maintenance;
        _stop.Dispose();
        Session.CheckpointChanged -= OnCheckpoint;
        Session.StateChanged -= OnState;
        Session.Changed -= OnCrewChanged;
        if (_inputWatcher != null)
        {
            await _inputWatcher.InvokeVoidAsync("dispose");
            await _inputWatcher.DisposeAsync();
        }
        Session.MessageReceived -= OnMessage;
        Session.Failed -= OnFailure;
        Session.Diagnostic -= OnDiagnostic;
        if (_locationWatcher != null)
        {
            await _locationWatcher.InvokeVoidAsync("dispose");
            await _locationWatcher.DisposeAsync();
        }
        _receiver?.Dispose();
        await Session.ResetAsync();
    }
}
