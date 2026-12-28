using ModbusMonitor.Models;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Threading.Channels;

namespace ModbusMonitor.Services;

public sealed class DeviceSession : IAsyncDisposable
{
    private readonly DeviceConfig _cfg;
    private readonly ITransportGroup _group;
    private readonly ChannelWriter<Sample> _samples;
    private readonly List<ReadBlock> _plan;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private int _backoffMs = 1000;
    private readonly object _statsLock = new();

    public DeviceStats Stats { get; } = new();

    public DeviceSession(DeviceConfig cfg, ITransportGroup group, ChannelWriter<Sample> samples)
    {
        _cfg = cfg;
        _group = group;
        _samples = samples;
        _plan = ReadPlanBuilder.Build(cfg);
        Stats.State = DeviceState.Disconnected;
    }

    public void Start() => _loop = Task.Run(() => RunAsync(_cts.Token));

    private async Task RunAsync(CancellationToken ct)
    {
        // DeviceSession.RunAsync 循环开始前
        lock (_statsLock) { Stats.State = DeviceState.Connecting; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_plan.Count == 0)
                {
                    await Task.Delay(1000, ct);
                    continue;
                }

                await PollOnceAsync(ct);
                _backoffMs = 1000;
                await Task.Delay(Math.Max(10, _cfg.PollIntervalMs), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                lock (_statsLock)
                {
                    Stats.ConsecutiveFailures++;
                    Stats.LastError = ex.Message;
                    Stats.State = Stats.ConsecutiveFailures >= _cfg.MaxConsecutiveFailures
                        ? DeviceState.Reconnecting
                        : DeviceState.Degraded;
                }

                var jitter = Random.Shared.Next(0, 300);
                await Task.Delay(_backoffMs + jitter, ct);
                _backoffMs = Math.Min(_backoffMs * 2, 60000);

                lock (_statsLock) { Stats.Reconnects++; }
            }
        }
    }

    private async Task PollOnceAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var okBlocks = 0;

        foreach (var block in _plan)
        {
            object? result = null;

            try
            {
                result = await _group.ExecuteAsync<object?>(
                    _cfg.SlaveId,
                    async master =>
                    {
                        return block.Kind switch
                        {
                            RegisterKind.Holding =>
                                (object)await master.ReadHoldingRegistersAsync(_cfg.SlaveId, block.Start, block.Count),
                            RegisterKind.Input =>
                                (object)await master.ReadInputRegistersAsync(_cfg.SlaveId, block.Start, block.Count),
                            RegisterKind.Coil =>
                                (object)await master.ReadCoilsAsync(_cfg.SlaveId, block.Start, block.Count),
                            RegisterKind.DiscreteInput =>
                                (object)await master.ReadInputsAsync(_cfg.SlaveId, block.Start, block.Count),
                            _ => throw new NotSupportedException()
                        };
                    },
                    _cfg.RequestTimeoutMs,
                    ct);
            }
            catch
            {
                result = null;
            }

            if (result is null) continue;
            okBlocks++;

            foreach (var plan in block.Tags)
            {
                double? raw = null;

                if (result is ushort[] regs)
                {
                    raw = DecodeRegister(regs, plan);
                }
                else if (result is bool[] coils)
                {
                    if (plan.Offset < coils.Length)
                        raw = coils[plan.Offset] ? 1.0 : 0.0;
                }

                if (raw is null) continue;

                var value = raw.Value * (plan.Tag.Scale ?? 1.0) + (plan.Tag.Offset ?? 0.0);

                var sample = new Sample
                {
                    DeviceId = _cfg.Id,
                    TagId = plan.Tag.Id,
                    Value = value,
                    TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    Quality = Quality.Good
                };

                await _samples.WriteAsync(sample, ct);

                lock (_statsLock) { Stats.SamplesOut++; }
            }
        }

        sw.Stop();

        lock (_statsLock)
        {
            Stats.TotalRequests += _plan.Count;
            Stats.FailedRequests += _plan.Count - okBlocks;

            if (okBlocks > 0)
            {
                Stats.LastSuccessUtc = DateTime.UtcNow;
                Stats.ConsecutiveFailures = 0;
                Stats.State = okBlocks == _plan.Count ? DeviceState.Connected : DeviceState.Degraded;
                Stats.AvgLatencyMs = Stats.AvgLatencyMs == 0
                    ? sw.Elapsed.TotalMilliseconds
                    : Stats.AvgLatencyMs * 0.9 + sw.Elapsed.TotalMilliseconds * 0.1;
            }
        }

        if (okBlocks == 0)
            throw new IOException("所有读取块均失败");
    }

    private static double? DecodeRegister(ushort[] regs, TagPlan plan)
    {
        var t = plan.Tag.DataType;
        var offset = plan.Offset;
        if (offset >= regs.Length) return null;

        if (t == TagDataType.Bool) return regs[offset] != 0 ? 1 : 0;
        if (t == TagDataType.UInt16) return regs[offset];
        if (t == TagDataType.Int16) return (short)regs[offset];

        if (t == TagDataType.UInt32)
            return CombineUInt32(regs[offset], regs[offset + 1], plan.Tag.ByteOrder);

        if (t == TagDataType.Int32)
            return (int)CombineUInt32(regs[offset], regs[offset + 1], plan.Tag.ByteOrder);

        if (t == TagDataType.Float32)
            return BitConverter.UInt32BitsToSingle(CombineUInt32(regs[offset], regs[offset + 1], plan.Tag.ByteOrder));

        if (t == TagDataType.Float64)
        {
            var b = new byte[8];
            BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(0, 2), regs[offset]);
            BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(2, 2), regs[offset + 1]);
            BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4, 2), regs[offset + 2]);
            BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(6, 2), regs[offset + 3]);
            return BinaryPrimitives.ReadDoubleBigEndian(b);
        }

        return null;
    }

    private static uint CombineUInt32(ushort a, ushort b, ByteOrder order)
    {
        return order switch
        {
            ByteOrder.ABCD => ((uint)a << 16) | b,
            ByteOrder.CDAB => ((uint)b << 16) | a,
            ByteOrder.BADC => ((uint)SwapBytes(a) << 16) | SwapBytes(b),
            ByteOrder.DCBA => ((uint)SwapBytes(b) << 16) | SwapBytes(a),
            _ => ((uint)a << 16) | b
        };
    }

    private static ushort SwapBytes(ushort v) => (ushort)((v >> 8) | (v << 8));

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop is not null)
        {
            try { await _loop; } catch { }
        }
        _cts.Dispose();
    }
}