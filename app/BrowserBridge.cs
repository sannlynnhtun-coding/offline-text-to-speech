namespace OfflineSpeech;

internal sealed record BrowserRequest(string Action, string? Text = null);
internal sealed record BrowserReply(bool Success, string? Error = null);

internal static class BrowserBridge
{
    private const int MaxMessageSize = 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string PipeName { get; } = GetPipeName();

    private static string GetPipeName()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();

        return $"OfflineSpeech-{identity.User?.Value}-{process.SessionId}";
    }

    public static async Task RunNativeHostAsync(string origin)
    {
        #region Accept one native message from the registered extension

        await using var input = Console.OpenStandardInput();
        await using var output = Console.OpenStandardOutput();

        BrowserReply reply;
        try
        {
            if (!IsAllowedExtension(origin))
            {
                reply = new BrowserReply(false, "Unrecognized browser extension.");
            }
            else
            {
                var request = await ReadAsync<BrowserRequest>(input, CancellationToken.None);
                reply = request?.Action switch
                {
                    "speak" when !string.IsNullOrWhiteSpace(request.Text) => await SendToAppAsync(request, startIfNeeded: true),
                    "stop" => await SendToAppAsync(request),
                    _ => new BrowserReply(false, "Select some readable text first.")
                };
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            reply = new BrowserReply(false, "The browser message could not be read.");
        }

        try
        {
            await WriteAsync(output, reply, CancellationToken.None);
        }
        catch (IOException)
        {
            Trace.TraceInformation("RunNativeHostAsync: browser closed the native connection");
        }

        #endregion
    }

    private static bool IsAllowedExtension(string origin)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "NativeMessagingHost.json");
        using var file = File.OpenRead(path);
        using var manifest = JsonDocument.Parse(file);

        return manifest.RootElement.TryGetProperty("allowed_origins", out var origins)
            && origins.ValueKind == JsonValueKind.Array
            && origins.EnumerateArray().Any(allowed => allowed.ValueKind == JsonValueKind.String
                && allowed.GetString() == origin);
    }

    public static async Task<BrowserReply> SendToAppAsync(BrowserRequest request, bool startIfNeeded = false)
    {
        #region Connect to the current user's running desktop app

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        try
        {
            try
            {
                await pipe.ConnectAsync(startIfNeeded ? 200 : 4000, timeout.Token);
            }
            catch (TimeoutException) when (startIfNeeded)
            {
                var executable = Environment.ProcessPath;
                if (executable is null)
                    return new BrowserReply(false, "Offline Speech could not be started.");

                var start = new ProcessStartInfo
                {
                    FileName = executable,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                start.ArgumentList.Add("--tray");
                using var process = Process.Start(start);
                await pipe.ConnectAsync(timeout.Token);
            }

            await WriteAsync(pipe, request, timeout.Token);

            var reply = await ReadAsync<BrowserReply>(pipe, timeout.Token);
            return reply ?? new BrowserReply(false, "Offline Speech did not respond.");
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException or IOException or Win32Exception or JsonException)
        {
            return new BrowserReply(false, "Offline Speech did not respond. Open the Windows app and try again.");
        }

        #endregion
    }

    public static async Task ListenAsync(MainWindow window, DispatcherQueue dispatcher, CancellationToken cancellationToken)
    {
        #region Forward local requests to the WinUI thread

        while (!cancellationToken.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(
                PipeName,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(10));

                var request = await ReadAsync<BrowserRequest>(pipe, requestTimeout.Token);
                if (request is null)
                    continue;

                var result = new TaskCompletionSource<BrowserReply>(TaskCreationOptions.RunContinuationsAsynchronously);
                var queued = dispatcher.TryEnqueue(() =>
                {
                    if (!requestTimeout.IsCancellationRequested)
                        result.TrySetResult(window.HandleBrowserRequest(request));
                });
                if (!queued)
                    return;

                var reply = await result.Task.WaitAsync(requestTimeout.Token);
                await WriteAsync(pipe, reply, requestTimeout.Token);
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException or JsonException)
            {
                Trace.TraceInformation("ListenAsync: local connection ended ({0})", exception.GetType().Name);
            }
        }

        #endregion
    }

    private static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
    {
        #region Read a length-prefixed UTF-8 message

        var header = new byte[sizeof(int)];
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        if (read == 0)
            return null;

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (read != header.Length || length <= 0 || length > MaxMessageSize)
            throw new IOException("Invalid browser message length.");

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken);
        return JsonSerializer.Deserialize<T>(payload, JsonOptions);

        #endregion
    }

    private static async Task WriteAsync<T>(Stream stream, T value, CancellationToken cancellationToken)
    {
        #region Write the frame header and JSON payload

        var payload = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
        if (payload.Length > MaxMessageSize)
            throw new IOException("Browser message is too long.");

        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(payload, cancellationToken);
        await stream.FlushAsync(cancellationToken);

        #endregion
    }
}
