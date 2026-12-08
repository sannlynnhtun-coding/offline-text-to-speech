namespace OfflineSpeech;

public sealed partial class MainWindow : Window
{
    private readonly SpeechEngine _engine = new();
    private readonly WindowsHotkey _hotkey = new();
    private readonly Forms.NotifyIcon _tray;
    private readonly Forms.ContextMenuStrip _trayMenu;
    private readonly DrawingIcon _trayIcon;
    private readonly string _settingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Offline Speech");

    private CancellationTokenSource? _generation;
    private SpeechPlayback? _playback;
    private string? _audioPath;
    private bool _exiting;
    private bool _saving;

    public MainWindow()
    {
        InitializeComponent();

        AppWindow.Resize(new Windows.Graphics.SizeInt32(780, 570));
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "OfflineSpeech.ico");
        AppWindow.SetIcon(iconPath);
        _trayIcon = new DrawingIcon(iconPath);

        AppWindow.Closing += (_, args) =>
        {
            if (_exiting)
                return;

            args.Cancel = true;
            AppWindow.Hide();
        };

        _trayMenu = new Forms.ContextMenuStrip();
        _trayMenu.Items.Add("Open Offline Speech", null, (_, _) => ShowWindow());
        _trayMenu.Items.Add("Read Clipboard", null, (_, _) => QueueClipboardRead());
        _trayMenu.Items.Add("Stop", null, (_, _) => DispatcherQueue.TryEnqueue(Stop));
        _trayMenu.Items.Add(new Forms.ToolStripSeparator());
        _trayMenu.Items.Add("Exit", null, (_, _) => DispatcherQueue.TryEnqueue(Exit));

        _tray = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            ContextMenuStrip = _trayMenu,
            Text = "Offline Speech (Shoon)",
            Visible = true
        };

        _tray.DoubleClick += (_, _) => ShowWindow();
        _hotkey.Pressed += QueueClipboardRead;

        for (var key = 'A'; key <= 'Z'; key++)
            ShortcutKey.Items.Add(key.ToString());

        var savedKey = ReadShortcut();
        ShortcutKey.SelectedItem = savedKey.ToString();
        RegisterShortcut(savedKey, save: false);
    }

    private async void Speak_Click(object sender, RoutedEventArgs args)
    {
        await SpeakAsync(SpeechText.Text);
    }

    private void QueueClipboardRead()
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            string text;
            try
            {
                text = Forms.Clipboard.GetText(Forms.TextDataFormat.UnicodeText);
            }
            catch (ExternalException)
            {
                ShowStatus("Clipboard ကို ဖတ်၍ မရသေးပါ။ ထပ်စမ်းပါ။", "Could not read the clipboard. Try again.");
                return;
            }

            await SpeakAsync(text);
        });
    }

    internal BrowserReply HandleBrowserRequest(BrowserRequest request)
    {
        #region Route the local command to the existing playback workflow

        if (_exiting)
            return new BrowserReply(false, "Offline Speech is closing.");

        switch (request.Action)
        {
            case "speak" when !string.IsNullOrWhiteSpace(request.Text):
                if (_generation is not null || _saving)
                    return new BrowserReply(false, "Offline Speech is busy. Stop the current request and try again.");

                _ = SpeakAsync(request.Text);
                return new BrowserReply(true);

            case "stop":
                Stop();
                return new BrowserReply(true);

            case "show":
                Open();
                return new BrowserReply(true);

            default:
                return new BrowserReply(false, "No readable selection was supplied.");
        }

        #endregion
    }

    private async Task SpeakAsync(string text)
    {
        #region Validate the request

        if (_exiting || _saving)
            return;

        if (string.IsNullOrWhiteSpace(text))
        {
            ShowStatus("ဖတ်ပြမည့် စာသား မရှိပါ။ စာထည့်ပါ သို့မဟုတ် စာသားကူးယူပါ။", "No text to read. Enter or copy some text.");
            return;
        }

        if (_generation is not null)
        {
            ShowStatus("အသံထုတ်နေပါသည်။ ခဏစောင့်ပါ သို့မဟုတ် ရပ်ရန် နှိပ်ပါ။", "Speech is being generated. Wait or choose Stop.");
            return;
        }

        #endregion

        #region Generate and play speech

        using var generation = new CancellationTokenSource();
        var output = Path.Combine(Path.GetTempPath(), $"OfflineSpeech-{Guid.NewGuid():N}.wav");

        _generation = generation;
        ClearAudio();
        SpeakButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        ShowStatus("အသံထုတ်နေပါသည်…");

        try
        {
            var playback = new SpeechPlayback();
            _playback = playback;
            playback.Ended += () => DispatcherQueue.TryEnqueue(() =>
            {
                if (_playback != playback)
                    return;

                StopPlayback();
                StopButton.IsEnabled = false;
                ShowStatus("ဖတ်ပြပြီးပါပြီ။");
            });
            playback.Failed += () => DispatcherQueue.TryEnqueue(() =>
            {
                if (_playback != playback)
                    return;

                StopPlayback();
                StopButton.IsEnabled = _generation is not null;
                ShowStatus(
                    "အသံဖွင့်၍ မရပါ။ WAV ဖိုင်အဖြစ် သိမ်းရန် အသံထုတ်ခြင်း ပြီးဆုံးသည်အထိ စောင့်ပါ။",
                    "Could not play audio. Wait for generation to finish before saving a WAV file.");
            });

            var result = await _engine.GenerateAsync(text, output, chunk =>
            {
                if (playback.Enqueue(chunk))
                    ShowStatus("ဖတ်ပြနေပါသည်…");
            }, generation.Token);

            if (!result.Success)
            {
                ShowStatus(result.Reason, "Could not generate speech. Open Offline Speech for details.");
                return;
            }

            generation.Token.ThrowIfCancellationRequested();
            _audioPath = output;
            SaveButton.IsEnabled = true;
            playback.Complete();

            if (_playback is null)
            {
                StopButton.IsEnabled = false;
                ShowStatus("အသံဖွင့်၍ မရပါ။ WAV ဖိုင်အဖြစ် သိမ်းနိုင်ပါသည်။", "Could not play audio. You can still save the WAV file.");
            }
        }
        catch (OperationCanceledException) when (generation.IsCancellationRequested)
        {
            ShowStatus("ရပ်ထားပါသည်။");
        }
        catch (Exception exception) when (exception is IOException or Win32Exception or UnauthorizedAccessException or COMException)
        {
            Trace.TraceError("SpeakAsync: generation or playback failed ({0})", exception.GetType().Name);
            ShowStatus("အသံထုတ်ခြင်း မအောင်မြင်ပါ။ ထပ်စမ်းပါ။", "Could not generate speech. Try again.");
        }
        finally
        {
            _generation = null;

            if (!SaveButton.IsEnabled)
            {
                ClearAudio();
                DeleteAudio(output);
                StopButton.IsEnabled = false;
            }

            SpeakButton.IsEnabled = true;
        }

        #endregion
    }

    private void Stop_Click(object sender, RoutedEventArgs args) => Stop();

    private void Stop()
    {
        _generation?.Cancel();
        StopPlayback();
        StopButton.IsEnabled = false;
        ShowStatus("ရပ်ထားပါသည်။");
    }

    private void Save_Click(object sender, RoutedEventArgs args)
    {
        if (_audioPath is null)
            return;

        using var dialog = new Forms.SaveFileDialog
        {
            Filter = "WAV audio (*.wav)|*.wav",
            DefaultExt = "wav",
            FileName = "speech.wav"
        };

        try
        {
            _saving = true;
            if (dialog.ShowDialog() != Forms.DialogResult.OK)
                return;

            File.Copy(_audioPath, dialog.FileName, overwrite: true);
            ShowStatus("WAV ဖိုင် သိမ်းပြီးပါပြီ။");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowStatus("WAV ဖိုင် သိမ်း၍ မရပါ။ အခြားဖိုလ်ဒါတစ်ခု ရွေးပါ။", "Could not save the WAV file. Choose another folder.");
        }
        finally
        {
            _saving = false;
        }
    }

    private void Shortcut_Click(object sender, RoutedEventArgs args)
    {
        if (ShortcutKey.SelectedItem is string key)
            RegisterShortcut(key[0], save: true);
    }

    private void RegisterShortcut(char key, bool save)
    {
        var registered = _hotkey.TryRegister(key);
        if (!registered)
        {
            ShowStatus($"Ctrl+Alt+{key} ကို ရယူ၍ မရပါ။ အခြား key ကို ရွေးပါ။", $"Ctrl+Alt+{key} is unavailable. Choose another key.");
            return;
        }

        if (save)
        {
            try
            {
                Directory.CreateDirectory(_settingsDirectory);
                File.WriteAllText(Path.Combine(_settingsDirectory, "shortcut.txt"), key.ToString());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                ShowStatus($"Ctrl+Alt+{key} သုံးနိုင်ပါသည်။ ရွေးချယ်မှုကို သိမ်း၍ မရပါ။", $"Ctrl+Alt+{key} works, but the setting could not be saved.");
                return;
            }
        }

        ShowStatus($"စာသားကို ကူးပြီး Ctrl+Alt+{key} ဖြင့် ဖတ်ပြနိုင်ပါသည်။");
    }

    private char ReadShortcut()
    {
        try
        {
            var path = Path.Combine(_settingsDirectory, "shortcut.txt");
            var value = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            if (value.Length == 1 && value[0] is >= 'A' and <= 'Z')
                return value[0];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("ReadShortcut: settings could not be read");
        }

        return 'R';
    }

    internal void Open()
    {
        #region Show the main window maximized with standard Windows controls

        if (AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();

        Activate();

        #endregion
    }

    private void ShowWindow() => DispatcherQueue.TryEnqueue(Open);

    private void ShowStatus(string message, string? trayMessage = null)
    {
        Status.Text = message;
        if (trayMessage is not null && !AppWindow.IsVisible)
        {
            _tray.BalloonTipTitle = "Offline Speech";
            _tray.BalloonTipText = trayMessage;
            _tray.ShowBalloonTip(3000);
        }
    }

    private void ClearAudio()
    {
        StopPlayback();
        DeleteAudio(_audioPath);
        _audioPath = null;
        SaveButton.IsEnabled = false;
    }

    private void StopPlayback()
    {
        var playback = _playback;
        _playback = null;
        playback?.Dispose();
    }

    private static void DeleteAudio(string? path)
    {
        if (path is null)
            return;

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("DeleteAudio: temporary WAV could not be deleted");
        }
    }

    private async void Exit()
    {
        if (_exiting)
            return;

        _exiting = true;
        _generation?.Cancel();

        while (_generation is not null)
            await Task.Delay(25);

        ClearAudio();
        _hotkey.Dispose();
        _tray.Dispose();
        _trayIcon.Dispose();
        _trayMenu.Dispose();
        Close();
    }
}
