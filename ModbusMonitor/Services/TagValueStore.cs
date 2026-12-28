using System.Collections.Concurrent;
using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed class TagValueStore
{
    private readonly ConcurrentDictionary<(string DeviceId, string TagId), Sample> _values = new();

    public void Update(Sample sample)
    {
        _values[(sample.DeviceId, sample.TagId)] = sample;
    }

    public Sample? Get(string deviceId, string tagId)
    {
        return _values.TryGetValue((deviceId, tagId), out var s) ? s : null;
    }
}