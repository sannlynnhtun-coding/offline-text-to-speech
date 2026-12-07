namespace OfflineSpeech;

public partial class App : Application
{
    private MainWindow? _window;
    private readonly bool _startInTray;
    private readonly CancellationTokenSource _browserServer = new();

    public App(bool startInTray)
    {
        _startInTray = startInTray;
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Closed += (_, _) => _browserServer.Cancel();
        var dispatcher = _window.DispatcherQueue;
        _ = Task.Run(() => BrowserBridge.ListenAsync(_window, dispatcher, _browserServer.Token));

        if (!_startInTray)
            _window.Open();
    }
}
