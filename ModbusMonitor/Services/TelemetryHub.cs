using System.Threading.Channels;
using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed class TelemetryHub : IAsyncDisposable
{
    private readonly Channel<Sample> _input;
    private readonly Channel<Sample> _realtime;
    private readonly Channel<Sample> _history;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pump;

    public ChannelReader<Sample> Realtime => _realtime.Reader;
    public ChannelReader<Sample> History => _history.Reader;
    public ChannelWriter<Sample> Input => _input.Writer;

    public TelemetryHub()
    {
        _input = Channel.CreateBounded<Sample>(new BoundedChannelOptions(65536)
        {
            FullMode = BoundedChannelFullMode.Wait
        });

        _realtime = Channel.CreateBounded<Sample>(new BoundedChannelOptions(8192)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

        _history = Channel.CreateBounded<Sample>(new BoundedChannelOptions(65536)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });

        _pump = Task.Run(PumpAsync);
    }

    private async Task PumpAsync()
    {
        try
        {
            await foreach (var s in _input.Reader.ReadAllAsync(_cts.Token))
            {
                _realtime.Writer.TryWrite(s);
                await _history.Writer.WriteAsync(s, _cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _realtime.Writer.TryComplete();
            _history.Writer.TryComplete();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _input.Writer.TryComplete();

        try { await _pump; } catch { }
        _cts.Dispose();
    }
}