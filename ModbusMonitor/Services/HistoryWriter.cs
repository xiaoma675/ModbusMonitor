using System.Threading.Channels;
using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed class HistoryWriter : IAsyncDisposable
{
    private readonly ChannelReader<Sample> _reader;
    private readonly SqliteHistoryStore _store;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;

    public HistoryWriter(ChannelReader<Sample> reader, SqliteHistoryStore store)
    {
        _reader = reader;
        _store = store;
    }

    public void Start() => _task = Task.Run(RunAsync);

    private async Task RunAsync()
    {
        var batch = new List<Sample>(1024);
        var lastFlush = Environment.TickCount64;

        try
        {
            await foreach (var s in _reader.ReadAllAsync(_cts.Token))
            {
                batch.Add(s);

                if (batch.Count >= 1000 || Environment.TickCount64 - lastFlush >= 500)
                {
                    await _store.WriteBatchAsync(batch, _cts.Token);
                    batch.Clear();
                    lastFlush = Environment.TickCount64;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (batch.Count > 0)
            {
                try { await _store.WriteBatchAsync(batch, CancellationToken.None); } catch { }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();

        if (_task is not null)
        {
            try { await _task; } catch { }
        }

        _cts.Dispose();
    }
}