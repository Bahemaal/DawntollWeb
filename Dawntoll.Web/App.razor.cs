using Dawntoll.Core;
using Dawntoll.Web.Browser;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Dawntoll.Web;

public partial class App
{
    [Inject] private CrewSession Session { get; set; } = null!;
    [Inject] private BrowserBridge Browser { get; set; } = null!;
    [Inject] private NavigationManager Navigation { get; set; } = null!;
    private IJSObjectReference? _locationWatcher;
    private IJSObjectReference? _inputWatcher;
    private bool LocalGamepad { get; set; }
    private bool RemoteGamepad { get; set; }
    private DotNetObjectReference<App>? _receiver;
    private bool _scrollMessages;
    private bool _disposed;
    private string? _pendingLocation;
    private readonly Queue<string> _diagnostics = [];

    private bool HostRole { get; set; } = true;
    private bool Busy { get; set; }
    private bool Supported { get; set; } = true;
    private bool Sending { get; set; }
    private bool ControlsLocked => Busy || !Supported;
    private string Phase { get; set; } = "idle";
    private bool Connected => Phase == "connected";
    private bool AnswerAccepted { get; set; }
    private bool ShowCreate { get; set; } = true;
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
        "gathering" => "Поиск адресов", "waiting" => "Ждём ответ", "connecting" => "Соединяемся", "connected" => "В эфире · 2/2", "failed" => "Нет соединения", "closed" => "Канал закрыт", "disconnected" => "Связь прервана", _ => "Нет связи"
    };

    protected override void OnInitialized()
    {
        Session.StateChanged += OnState;
        Session.RemoteInputChanged += OnRemoteInput;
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
                else
                {
                    _receiver = DotNetObjectReference.Create(this);
                    _inputWatcher = await module.InvokeAsync<IJSObjectReference>("watchInput", _receiver);
                    _locationWatcher = await module.InvokeAsync<IJSObjectReference>("watchLocation", _receiver);
                    await ImportAsync(Navigation.Uri);
                }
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
    private void OnRemoteInput(bool gamepad) => _ = InvokeAsync(() => { RemoteGamepad = gamepad; StateHasChanged(); });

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
        if (Connected) _ = ReportInputAsync();
        if (Connected) { ShowExchange = false; ShowOutput = false; SetNotice("Попутчик на связи. Проверьте канал сообщением."); }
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

    private async Task SelectRoleAsync(bool host)
    {
        await Session.ResetAsync();
        HostRole = host;
        AnswerAccepted = false;
        ShowCreate = host;
        ShowExchange = !host;
        ShowOutput = false;
        ShowReset = false;
        SignalInput = SignalOutput = SignalFeedback = MessageText = "";
        SignalValid = InputInvalid = false;
        _diagnostics.Clear();
        Messages.Clear();
        SetNotice("");
    }

    private void ValidateInput()
    {
        SignalValid = InputInvalid = false;
        SignalFeedback = "";
        if (string.IsNullOrWhiteSpace(SignalInput)) return;
        try
        {
            SignalCodec.Decode(SignalInput, HostRole ? "answer" : "offer");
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
        ShowLink(await Session.HostAsync());
        ShowCreate = false;
        ShowExchange = true;
        SetNotice("Приглашение готово. Ждём ответ попутчика.");
    });

    private async Task CreateAnswerAsync(string input)
    {
        ShowLink(await Session.JoinAsync(input));
        ShowExchange = false;
        SetNotice("Ответ готов. Отправьте его хосту и оставьте эту вкладку открытой.");
    }

    private Task ApplyAsync() => RunAsync(async () =>
    {
        if (HostRole)
        {
            await Session.AcceptAsync(SignalInput);
            AnswerAccepted = true;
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
    public Task OnLocationChanged(string location) => InvokeAsync(async () => { await ImportAsync(location); StateHasChanged(); });

    private async Task ImportAsync(string location)
    {
        if (Busy) { _pendingLocation = location; return; }
        if (!new Uri(location).Fragment.Any()) return;
        await (await Browser.ModuleAsync()).InvokeVoidAsync("clearFragment");
        try
        {
            var signal = SignalCodec.Decode(location);
            if (signal.Type == "answer")
            {
                if (HostRole && Phase == "waiting") { SignalInput = location; ValidateInput(); SetNotice("Получен ответ гостя. Нажмите «Подключить гостя»."); }
                else SetNotice("Это ответ гостя (#answer=). Вставьте его в исходную вкладку хоста. Новая вкладка не восстанавливает сессию.", true);
                return;
            }
            await SelectRoleAsync(false);
            SignalInput = location;
            ValidateInput();
            await RunAsync(() => CreateAnswerAsync(location));
        }
        catch (Exception error) { SetNotice(FormatError(error), true); }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Session.StateChanged -= OnState;
        Session.RemoteInputChanged -= OnRemoteInput;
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
