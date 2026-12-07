namespace OfflineSpeech;

internal sealed class SpeechEngine
{
    public async Task<(bool Success, string Reason)> GenerateAsync(
        string text,
        string outputPath,
        Action<byte[]> onChunk,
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
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };

        start.ArgumentList.Add("-B");
        start.ArgumentList.Add(script);

        using var process = new Process
        {
            StartInfo = start
        };

        process.Start();
        var stderr = process.StandardError.ReadToEndAsync();

        #endregion

        #region Receive audio and finalize the WAV when synthesis succeeds

        try
        {
            await process.StandardInput.WriteAsync(text.AsMemory(), cancellationToken);
            process.StandardInput.Close();

            await using var wav = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            WriteHeader(wav, 0);

            var dataLength = await ReceiveChunksAsync(process.StandardOutput.BaseStream, wav, onChunk, cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode == 0 && dataLength > 0)
            {
                wav.Position = 0;
                WriteHeader(wav, dataLength);
                return (true, string.Empty);
            }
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

        // The child process diagnostics may include user input or local paths.
        Trace.TraceWarning("GenerateAsync: Python exited with code {0}", process.ExitCode);

        if (diagnostics.Contains("produced no phonemes", StringComparison.Ordinal))
            return (false, "ဒီစာသားမှ ဖတ်ပြနိုင်သော အသံထွက် မရပါ။");

        return (false, "အသံထုတ်၍ မရပါ။ စာပိုဒ်တိုဖြင့် ပြန်စမ်းပါ။");

        #endregion
    }

    private static async Task<uint> ReceiveChunksAsync(
        Stream output,
        Stream wav,
        Action<byte[]> onChunk,
        CancellationToken cancellationToken)
    {
        #region Read the framed PCM output and deliver complete chunks

        var header = new byte[sizeof(int)];
        uint dataLength = 0;

        while (true)
        {
            var read = await output.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            if (read == 0)
                return dataLength;

            var length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (read != header.Length || length <= 0 || length > 32 * 1024 * 1024 ||
                length % SpeechPlayback.BytesPerSample != 0 || length > uint.MaxValue - 36 - dataLength)
                throw new IOException("Invalid PCM chunk from Shoon.");

            var chunk = new byte[length];
            await output.ReadExactlyAsync(chunk, cancellationToken);
            await wav.WriteAsync(chunk, cancellationToken);
            dataLength += (uint)length;
            onChunk(chunk);
        }

        #endregion
    }

    private static void WriteHeader(Stream wav, uint dataLength)
    {
        #region Write the mono PCM WAV header

        const ushort channels = 1;
        const ushort blockAlign = channels * SpeechPlayback.BytesPerSample;
        using var writer = new BinaryWriter(wav, Encoding.ASCII, leaveOpen: true);

        writer.Write("RIFF"u8);
        writer.Write(36u + dataLength);
        writer.Write("WAVEfmt "u8);
        writer.Write(16u);
        writer.Write((ushort)1);
        writer.Write(channels);
        writer.Write(SpeechPlayback.SampleRate);
        writer.Write(SpeechPlayback.SampleRate * blockAlign);
        writer.Write(blockAlign);
        writer.Write((ushort)(SpeechPlayback.BytesPerSample * 8));
        writer.Write("data"u8);
        writer.Write(dataLength);

        #endregion
    }
}
