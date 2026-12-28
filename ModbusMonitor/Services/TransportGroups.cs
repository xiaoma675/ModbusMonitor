using System.IO.Ports;
using System.Net.Sockets;
using NModbus;
using NModbus.IO;

namespace ModbusMonitor.Services;

public interface ITransportGroup : IAsyncDisposable
{
    string GroupKey { get; }

    Task<T?> ExecuteAsync<T>(
        byte slaveId,
        Func<IModbusMaster, Task<T>> action,
        int timeoutMs,
        CancellationToken ct);
}

public sealed class TcpTransportGroup : ITransportGroup
{
    private readonly string _host;
    private readonly int _port;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ModbusFactory _factory = new();
    private TcpClient? _client;
    private IModbusMaster? _master;

    public string GroupKey { get; }

    public TcpTransportGroup(string groupKey, string host, int port)
    {
        GroupKey = groupKey;
        _host = host;
        _port = port;
    }

    public async Task<T?> ExecuteAsync<T>(
        byte slaveId,
        Func<IModbusMaster, Task<T>> action,
        int timeoutMs,
        CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_master is null) await ConnectAsync(ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeoutMs);
            return await action(_master!).WaitAsync(timeoutCts.Token);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ConnectAsync(CancellationToken ct)
    {
        _master?.Dispose();
        _client?.Dispose();

        var tcp = new TcpClient { NoDelay = true };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(3000);
        await tcp.ConnectAsync(_host, _port, cts.Token);

        _client = tcp;
        _master = _factory.CreateMaster(tcp);
    }

    public ValueTask DisposeAsync()
    {
        _master?.Dispose();
        _client?.Dispose();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}

public sealed class RtuTransportGroup : ITransportGroup
{
    private readonly string _com;
    private readonly int _baud;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ModbusFactory _factory = new();
    private SerialPort? _port;
    private IModbusMaster? _master;
    private readonly int _minIntervalMs = 20;

    public string GroupKey { get; }

    public RtuTransportGroup(string groupKey, string com, int baud)
    {
        GroupKey = groupKey;
        _com = com;
        _baud = baud;
    }

    public async Task<T?> ExecuteAsync<T>(
        byte slaveId,
        Func<IModbusMaster, Task<T>> action,
        int timeoutMs,
        CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_master is null) Connect();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeoutMs);
            var result = await action(_master!).WaitAsync(timeoutCts.Token);
            await Task.Delay(_minIntervalMs, ct);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Connect()
    {
        _master?.Dispose();
        _port?.Close();
        _port?.Dispose();

        _port = new SerialPort(_com, _baud, Parity.None, 8, StopBits.One)
        {
            ReadTimeout = 2000,
            WriteTimeout = 2000
        };
        _port.Open();
        _master = _factory.CreateRtuMaster(new SerialPortStreamResource(_port));
    }

    public ValueTask DisposeAsync()
    {
        _master?.Dispose();
        _port?.Dispose();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}

internal sealed class SerialPortStreamResource : IStreamResource
{
    private readonly SerialPort _port;

    public SerialPortStreamResource(SerialPort port)
    {
        _port = port;
    }

    public int InfiniteTimeout => -1;

    public int ReadTimeout
    {
        get => _port.ReadTimeout;
        set => _port.ReadTimeout = value;
    }

    public int WriteTimeout
    {
        get => _port.WriteTimeout;
        set => _port.WriteTimeout = value;
    }

    public void DiscardInBuffer() => _port.DiscardInBuffer();

    public int Read(byte[] buffer, int offset, int count)
        => _port.Read(buffer, offset, count);

    public void Write(byte[] buffer, int offset, int count)
        => _port.Write(buffer, offset, count);

    public void Dispose() => _port.Dispose();
}