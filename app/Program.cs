namespace OfflineSpeech;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        #region Dispatch a browser host request before starting WinUI

        if (args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.Ordinal))
        {
            BrowserBridge.RunNativeHostAsync(args[0]).GetAwaiter().GetResult();
            return;
        }

        #endregion

        #region Keep one desktop instance for this Windows session

        var startInTray = args.Length > 0 && args[0] == "--tray";
        using var instance = new Mutex(true, @"Local\" + BrowserBridge.PipeName, out var firstInstance);
        if (!firstInstance)
        {
            if (!startInTray)
                BrowserBridge.SendToAppAsync(new BrowserRequest("show")).GetAwaiter().GetResult();

            return;
        }

        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(_ =>
            {
                var queue = DispatcherQueue.GetForCurrentThread();
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(queue));
                new App(startInTray);
            });
        }
        finally
        {
            instance.ReleaseMutex();
        }

        #endregion
    }
}
