using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Web.Browser;
using Dawntoll.Web.Signaling;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Dawntoll.Web;

public partial class App
{
    [Inject] private CrewLobby Session { get; set; } = null!;
    [Inject] private BrowserBridge Browser { get; set; } = null!;
    [Inject] private NavigationManager Navigation { get; set; } = null!;
    private IJSObjectReference? _locationWatcher;
    private IJSObjectReference? _inputWatcher;
    private bool LocalGamepad { get; set; }
    private int Capacity { get; set; } = 6;
    private string InvitationMode { get; set; } = "personal";
    private string ServerAddress { get; set; } = "";
    private bool UseServer { get; set; }
    private bool Configuring => HostRole && !Session.Active && _rendezvous == null;
    private Rendezvous? _rendezvous;
    private Callsign? _serverCaptain;
    private bool SecurePage => new Uri(Navigation.Uri).Scheme == "https";

    private void StartRendezvous(SignalRoute route, Guid crew, int captain, CrewCheckpoint? saved)
    {
        _serverCaptain = Callsign.Get(captain);
        _rendezvous = new(Session, route, crew, captain, text => _ = InvokeAsync(() =>
        {
            if (_disposed) return;
            SetNotice(text);
            StateHasChanged();
        }), SetResourceSource);
        _rendezvous.Start(saved);
        ShowReset = true;
        ShowExchange = false;
        if (HostRole) { Phase = "waiting"; ShowLink(route.Invitation(crew, captain)); }
        else { Phase = "connecting"; ShowOutput = false; }
    }

    private async Task StopRendezvousAsync()
    {
        if (_rendezvous == null) return;
        var current = _rendezvous;
        _rendezvous = null;
        _serverCaptain = null;
        await current.DisposeAsync();
        SetResourceSource(null);
    }

    private void SetResourceSource(string? address) => _ = InvokeAsync(async () =>
    {
        if (!_disposed) await (await Browser.ModuleAsync()).InvokeVoidAsync("useResourceServer", address);
    });

    private bool Shared => InvitationMode == "shared";
    private DotNetObjectReference<App>? _receiver;
    private CrewCheckpoint? _saved;
    private bool _returnPrompt;
    private bool _returnOffer;
    private readonly CancellationTokenSource _stop = new();
    private Task? _maintenance;

    private readonly SemaphoreSlim _saveLock = new(1);

    private async Task<bool> SaveAsync()
    {
        await _saveLock.WaitAsync();
        try
        {
            if (_disposed) return true;
            var data = Session.Checkpoint();
            if (data == null) return true;
            var json = data.ToJson();
            var module = await Browser.ModuleAsync();
            if (data.World is { } frame && data.StartedAt is { } startedAt)
            {
                await module.InvokeVoidAsync("saveWorld", WorldEntry.From(data, frame, startedAt), json, _previousSolo);
                _previousSolo = null;
            }
            if (!Session.Active || Session.Id != data.Crew) return true;
            await module.InvokeVoidAsync("checkpoint", "write", json);
            _saved = data;
            return true;
        }
        catch (JSException error)
        {
            SetNotice($"Не удалось сохранить прогресс: {error.Message}", true);
            StateHasChanged();
            return false;
        }
        finally { _saveLock.Release(); }
    }

    [JSInvokable]
    public Task OnBackground() => SaveAsync();

    private void OnCheckpoint() => _ = InvokeAsync(SaveAsync);

    private async Task MaintainAsync(CancellationToken cancellation)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellation))
            {
                await Session.ProbeAsync();
                if (Session.Started) await SaveAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task ResumeAsync()
    {
        if (_saved == null) return;
        if (_saved.World?.Voyage.Phase == Core.Simulation.Voyages.VoyagePhase.Lost)
        {
            SetNotice("Рейс окончен. Начните новый рейс.", true);
            return;
        }
        if (_saved.Host)
        {
            Session.RestoreHost(_saved);
            HostRole = true;
            ShowReset = true;
            if (Session.Solo) { SetNotice(""); return; }
            Capacity = _saved.Capacity;
            InvitationMode = _saved.Shared ? "shared" : "personal";
            if (_saved.Route is { } route)
            {
                StartRendezvous(route, _saved.Crew, _saved.Captain, _saved);
                return;
            }
            SetNotice("Экипаж восстановлен. Передайте прежним участникам приглашения для возврата.");
        }
        else
        {
            HostRole = false;
            ShowReset = true;
            if (_saved.Route is { } route)
            {
                StartRendezvous(route, _saved.Crew, _saved.Captain, _saved);
                return;
            }
            _returnPrompt = true;
            SetNotice("Получите у хоста приглашение для возврата. Вставьте его в этой вкладке.");
        }
    }

    private Task InviteBackAsync(int name) => RunAsync(async () =>
    {
        ShowLink(await Session.ReturnInviteAsync(name));
        _returnOffer = ShowExchange = true;
        SetNotice($"Отправьте приглашение для возврата игроку {Callsign.Get(name).Name}.");
    });

    private async Task LeaveAsync()
    {
        if (Busy) return;
        Busy = true;
        try { await LeaveWorldAsync(); }
        finally { Busy = false; }
    }

    private async Task LeaveWorldAsync()
    {
        if (!await SaveAsync())
        {
            if (!Session.Solo) return;
            await RefreshWorldsAsync();
            if (SoloWorld == null || SoloWorld.Crew == Session.Id) return;
        }
        await StopRendezvousAsync();
        _previewSeed = Random.Shared.Next();
        await Session.LeaveAsync();
        try
        {
            var module = await Browser.ModuleAsync();
            await module.InvokeVoidAsync("checkpoint", "clear");
            await module.InvokeVoidAsync("clearFragment");
        }
        catch (JSException) { AddDiagnostic("CHECKPOINT_UNAVAILABLE"); }
        _saved = null;
        UseServer = false;
        _returnPrompt = _returnOffer = false;
        await SelectRoleAsync(true);
        await RefreshWorldsAsync();
    }

    private bool _scrollMessages;
    private bool _disposed;
    private string? _pendingLocation;
    private readonly Queue<string> _diagnostics = [];

    private bool HostRole { get; set; } = true;
    private bool Busy { get; set; }
    private bool Supported { get; set; } = true;
    private bool Sending { get; set; }
    private bool ControlsLocked => !_ready || Busy || !Supported;
    private string Phase { get; set; } = "idle";
    private bool Connected => Phase == "connected" && (!HostRole || Session.Members.Skip(1).Any());
    private bool ShowInviteTools => !Connected || HostRole && (Session.Started
        ? _rendezvous == null && (Session.Missing.Any() || _returnOffer)
        : Session.CanInvite || Session.CanAccept || Session.GatheringOriginalCrew || Session.Missing.Any());
    private bool ShowExchange { get; set; }
    private bool ShowOutput { get; set; }
    private bool ShowReset { get; set; }
    private string SignalInput { get; set; } = "";
    private string SignalOutput { get; set; } = "";
    private string SignalFeedback { get; set; } = "";
    private bool SignalValid { get; set; }
    private bool InputInvalid { get; set; }
    private string Notice { get; set; } = "";
    private bool NoticeError { get; set; }
    private string MessageText { get; set; } = "";
    private List<ChatMessage> Messages { get; } = [];
    private ElementReference OutputElement;
    private ElementReference MessagesElement;
    private string DiagnosticText => _diagnostics.Count == 0 ? "События соединения появятся здесь. Адреса и содержимое ссылок не записываются." : string.Join('\n', _diagnostics);
    private string StatusLabel => Phase switch
    {
        "gathering" => "Поиск адресов", "waiting" when _rendezvous != null => "Ждём попутчика", "waiting" => "Ждём ответ", "connecting" => "Соединяемся", "connected" => $"В эфире · {Session.Members.Count()}/{Session.Capacity}", "failed" => "Нет соединения", "closed" => "Канал закрыт", "disconnected" => "Связь прервана", _ => "Нет связи"
    };

    protected override void OnInitialized()
    {
        Session.StateChanged += OnState;
        Session.Changed += OnCrewChanged;
        Session.CheckpointChanged += OnCheckpoint;
        Session.MessageReceived += OnMessage;
        Session.Failed += OnFailure;
        Session.Diagnostic += OnDiagnostic;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                var module = await Browser.ModuleAsync();
                Supported = await module.InvokeAsync<bool>("supported");
                if (!Supported) SetNotice("Нужен современный браузер с WebRTC и HTTPS. Локально используйте localhost.", true);
                _receiver = DotNetObjectReference.Create(this);
                _inputWatcher = await module.InvokeAsync<IJSObjectReference>("watchInput", _receiver);
                _locationWatcher = await module.InvokeAsync<IJSObjectReference>("watchLocation", _receiver);
                try
                {
                    _saved = CrewLobby.Load(await module.InvokeAsync<string?>("checkpoint", "read"), out var unsupported);
                    if (unsupported) SetNotice(CrewCheckpoint.UnsupportedMessage + " Начните новый рейс.", true);
                }
                catch (JSException) { SetNotice("Хранилище вкладки недоступно.", true); }
                try { await RefreshWorldsAsync(); }
                catch (JSException) { SetNotice("Хранилище миров недоступно в этом браузере.", true); }
                if (_saved is { Host: true, World: { } world } live)
                {
                    var newer = _worlds.FirstOrDefault(w => w.Host && w.Crew == live.Crew && w.Tick > world.Tick);
                    if (newer is { Lost: true }) _saved = null;
                    else if (newer is { CanResume: true }) _saved = await ReadWorldAsync(newer) ?? live;
                }
                _ready = true;
                _maintenance = MaintainAsync(_stop.Token);
                if (Supported && _saved?.Route != null && new Uri(Navigation.Uri).Fragment.Length == 0) await ResumeAsync();
                else await ImportAsync(Navigation.Uri);
            }
            catch (Exception error) { SetNotice(FormatError(error), true); Supported = false; }
            StateHasChanged();
            return;
        }
        if (_scrollMessages)
        {
            _scrollMessages = false;
            await (await Browser.ModuleAsync()).InvokeVoidAsync("scrollToEnd", MessagesElement);
        }
    }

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
