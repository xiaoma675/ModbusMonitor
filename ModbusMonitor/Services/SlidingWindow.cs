using System.IO;
using System.Linq;

namespace ModbusMonitor.Services;

public class SlidingWindow
{
    private readonly Queue<(double Value, double XOaDate)> _queue = new();
    private readonly int _capacity;
    private readonly object _lock = new();

    public SlidingWindow(int capacity) => _capacity = capacity;

    public void Append(double value, long timestampMs)
    {
        var oa = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs).LocalDateTime.ToOADate();
        lock (_lock)
        {
            _queue.Enqueue((value, oa));
            while (_queue.Count > _capacity) _queue.Dequeue();
        }
    }

    public (double[] Values, double[] Xs) ToArrays()
    {
        lock (_lock)
        {
            var n = _queue.Count;
            var values = new double[n];
            var xs = new double[n];
            var i = 0;
            foreach (var (v, x) in _queue)
            {
                values[i] = v;
                xs[i] = x;
                i++;
            }
            return (values, xs);
        }
    }

    public int Count
    {
        get { lock (_lock) return _queue.Count; }
    }
}