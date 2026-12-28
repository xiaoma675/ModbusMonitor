using System.Threading.Channels;
using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed class AcquisitionHost : IAsyncDisposable
{
    private readonly AppConfig _cfg;
    private readonly ChannelWriter<Sample> _samples;
    private readonly Dictionary<string, ITransportGroup> _groups = new();
    private readonly Dictionary<string, DeviceSession> _sessions = new();

    public IReadOnlyDictionary<string, DeviceSession> Sessions => _sessions;

    public AcquisitionHost(AppConfig cfg, ChannelWriter<Sample> samples)
    {
        _cfg = cfg;
        _samples = samples;
    }

    public async Task StartAsync(CancellationToken ct)
    {
        foreach (var d in _cfg.Devices)
        {
            var key = GetGroupKey(d);
            if (!_groups.ContainsKey(key))
            {
                _groups[key] = d.Mode == ModbusMode.Tcp
                    ? new TcpTransportGroup(key, d.Host, d.Port)
                    : new RtuTransportGroup(key, d.ComPort!, d.BaudRate);
            }
        }

        using var gate = new SemaphoreSlim(8, 8);
        var tasks = _cfg.Devices.Select(async d =>
        {
            await gate.WaitAsync(ct);
            try
            {
                await Task.Delay(Random.Shared.Next(0, 500), ct);

                var groupKey = GetGroupKey(d);
                var session = new DeviceSession(d, _groups[groupKey], _samples);
                _sessions[d.Id] = session;
                session.Start();
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);
    }

    public async Task WriteControlAsync(ControlConfig control, CancellationToken ct)
    {
        var dev = _cfg.Devices.FirstOrDefault(d => d.Id == control.DeviceId)
                  ?? throw new InvalidOperationException("设备不存在");

        var group = _groups[GetGroupKey(dev)];

        await group.ExecuteAsync(
            dev.SlaveId,
            async master =>
            {
                if (control.Kind == RegisterKind.Coil)
                    await master.WriteSingleCoilAsync(dev.SlaveId, control.Address, control.Value);
                else
                    await master.WriteSingleRegisterAsync(dev.SlaveId, control.Address, (ushort)(control.Value ? 1 : 0));

                return true;
            },
            dev.RequestTimeoutMs,
            ct);
    }

    private string GetGroupKey(DeviceConfig d) => d.Mode == ModbusMode.Tcp
        ? (d.ConnectionMode == ConnectionMode.Shared ? $"tcp:{d.Host}:{d.Port}" : $"tcp-ded:{d.Id}")
        : $"rtu:{d.ComPort}:{d.BaudRate}";

    public async ValueTask DisposeAsync()
    {
        foreach (var s in _sessions.Values) await s.DisposeAsync();
        foreach (var g in _groups.Values) await g.DisposeAsync();

        _sessions.Clear();
        _groups.Clear();
    }
}