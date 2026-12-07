namespace OfflineSpeech;

internal sealed class SpeechPlayback : IDisposable
{
    internal const int SampleRate = 24000;
    internal const int BytesPerSample = 2;

    private const int SampleSize = SampleRate * BytesPerSample / 10;
    private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = true
    });
    private readonly MediaStreamSource _stream;
    private readonly MediaSource _source;
    private readonly MediaPlayer _player = new();
    private byte[] _chunk = [];
    private int _offset;
    private long _frames;
    private bool _started;
    private volatile bool _disposed;

    public event Action? Ended;
    public event Action? Failed;

    public SpeechPlayback()
    {
        var format = AudioEncodingProperties.CreatePcm(SampleRate, 1, BytesPerSample * 8);
        _stream = new MediaStreamSource(new AudioStreamDescriptor(format))
        {
            CanSeek = false,
            BufferTime = TimeSpan.FromMilliseconds(150)
        };

        _stream.SampleRequested += SupplySample;
        _source = MediaSource.CreateFromMediaStreamSource(_stream);
        _player.MediaEnded += (_, _) => Ended?.Invoke();
        _player.MediaFailed += (_, _) => Failed?.Invoke();
    }

    public bool Enqueue(byte[] chunk)
    {
        #region Start playback once the first chunk is available

        if (!_chunks.Writer.TryWrite(chunk) || _started)
            return false;

        _started = true;
        _player.Source = _source;
        _player.Play();
        return true;

        #endregion
    }

    public void Complete() => _chunks.Writer.TryComplete();

    private async void SupplySample(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs args)
    {
        #region Wait for audio from the producer

        var request = args.Request;
        var deferral = request.GetDeferral();

        try
        {
            if (_offset == _chunk.Length)
            {
                var available = await WaitForChunkAsync(request).ConfigureAwait(false);
                if (_disposed || !available || !_chunks.Reader.TryRead(out var chunk))
                    return;

                _chunk = chunk;
                _offset = 0;
            }

            var length = Math.Min(SampleSize, _chunk.Length - _offset);
            var timestamp = TimeSpan.FromTicks(_frames * TimeSpan.TicksPerSecond / SampleRate);
            _frames += length / BytesPerSample;
            var end = TimeSpan.FromTicks(_frames * TimeSpan.TicksPerSecond / SampleRate);

            var sample = MediaStreamSample.CreateFromBuffer(_chunk.AsBuffer(_offset, length), timestamp);
            sample.Duration = end - timestamp;
            request.Sample = sample;
            _offset += length;
        }
        catch (Exception exception) when (exception is COMException or ObjectDisposedException)
        {
            if (!_disposed)
                Failed?.Invoke();
        }
        finally
        {
            try
            {
                deferral.Complete();
            }
            catch (COMException) when (_disposed)
            {
                // The media pipeline can close a pending request when playback is stopped.
            }
        }

        #endregion
    }

    private async ValueTask<bool> WaitForChunkAsync(MediaStreamSourceSampleRequest request)
    {
        #region Keep the media request active when synthesis falls behind

        var availability = _chunks.Reader.WaitToReadAsync();
        if (availability.IsCompletedSuccessfully)
            return availability.Result;

        var ready = availability.AsTask();
        while (await Task.WhenAny(ready, Task.Delay(500)).ConfigureAwait(false) != ready)
        {
            if (_disposed)
                return false;

            request.ReportSampleProgress(0);
        }

        return await ready.ConfigureAwait(false);

        #endregion
    }

    public void Dispose()
    {
        _disposed = true;
        Complete();
        _stream.SampleRequested -= SupplySample;
        _player.Dispose();
        _source.Dispose();
    }
}
