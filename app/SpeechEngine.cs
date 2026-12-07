namespace OfflineSpeech;

internal sealed class SpeechEngine
{
    public async Task<(bool Success, string Reason)> GenerateAsync(
        string text,
        string outputPath,
        CancellationToken cancellationToken)
    {
        #region Start the packaged Python process

        var root = AppContext.BaseDirectory;
        var python = Path.Combine(root, "python", "python.exe");
        var script = Path.Combine(root, "nara", "speak.py");

        if (!File.Exists(python) || !File.Exists(script))
            return (false, "အသံထုတ်ရန် လိုအပ်သော ဖိုင်များ မတွေ့ပါ။ Offline installer ဖြင့် ပြန်တပ်ဆင်ပါ။");

        var start = new ProcessStartInfo
        {
            FileName = python,
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };

        start.ArgumentList.Add("-B");
        start.ArgumentList.Add(script);
        start.ArgumentList.Add(outputPath);

        using var process = new Process
        {
            StartInfo = start
        };

        process.Start();
        var stderr = process.StandardError.ReadToEndAsync();

        #endregion

        #region Send the text and check the generated file

        try
        {
            await process.StandardInput.WriteAsync(text.AsMemory(), cancellationToken);
            process.StandardInput.Close();
            await process.WaitForExitAsync(cancellationToken);
        }
        catch
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            throw;
        }

        var diagnostics = await stderr;
        if (process.ExitCode == 0 && File.Exists(outputPath))
            return (true, string.Empty);

        // The child process diagnostics may include user input or local paths.
        Trace.TraceWarning("GenerateAsync: Python exited with code {0}", process.ExitCode);

        if (diagnostics.Contains("produced no phonemes", StringComparison.Ordinal))
            return (false, "ဒီစာသားမှ ဖတ်ပြနိုင်သော အသံထွက် မရပါ။");

        return (false, "အသံထုတ်၍ မရပါ။ စာပိုဒ်တိုဖြင့် ပြန်စမ်းပါ။");

        #endregion
    }
}
