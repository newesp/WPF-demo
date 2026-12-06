using System.Threading.Channels;
using SmartRoomControl.Shared.Networking;

namespace SmartRoomControl.Shared.Concurrency;

/// <summary>
/// Bounded Producer-Consumer pipeline backed by System.Threading.Channels.
/// Absorbs high-frequency socket log frames across multiple background threads and flushes them in batches to the UI.
/// </summary>
public sealed class ProtocolLogPipeline : IAsyncDisposable
{
    private readonly Channel<ProtocolLogEntry> _channel;
    private readonly Func<IReadOnlyList<ProtocolLogEntry>, Task> _onBatchAsync;
    private readonly int _maxBatchSize;
    private readonly int _flushIntervalMs;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _consumerTask;
    private int _disposed;

    public ProtocolLogPipeline(
        Func<IReadOnlyList<ProtocolLogEntry>, Task> onBatchAsync,
        int capacity = 500,
        int maxBatchSize = 50,
        int flushIntervalMs = 50)
    {
        _onBatchAsync = onBatchAsync;
        _maxBatchSize = Math.Max(1, maxBatchSize);
        _flushIntervalMs = Math.Max(0, flushIntervalMs);

        _channel = Channel.CreateBounded<ProtocolLogEntry>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        _consumerTask = Task.Run(ConsumeLoopAsync);
    }

    public bool Enqueue(ProtocolLogEntry entry)
    {
        if (Volatile.Read(ref _disposed) == 1)
        {
            return false;
        }

        return _channel.Writer.TryWrite(entry);
    }

    private async Task ConsumeLoopAsync()
    {
        var reader = _channel.Reader;
        var batch = new List<ProtocolLogEntry>(_maxBatchSize);

        try
        {
            while (await reader.WaitToReadAsync(_cts.Token).ConfigureAwait(false))
            {
                if (_flushIntervalMs > 0)
                {
                    try
                    {
                        await Task.Delay(_flushIntervalMs, _cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // Drain queued items below before exiting.
                    }
                }

                while (batch.Count < _maxBatchSize && reader.TryRead(out var entry))
                {
                    batch.Add(entry);
                }

                if (batch.Count > 0)
                {
                    var snapshot = batch.ToArray();
                    batch.Clear();
                    await _onBatchAsync(snapshot).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            while (reader.TryRead(out var entry))
            {
                batch.Add(entry);
            }

            if (batch.Count > 0)
            {
                await _onBatchAsync(batch.ToArray()).ConfigureAwait(false);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _channel.Writer.TryComplete();
        await _cts.CancelAsync().ConfigureAwait(false);

        try
        {
            await _consumerTask.ConfigureAwait(false);
        }
        catch
        {
            // Ignore shutdown exceptions.
        }

        _cts.Dispose();
    }
}
