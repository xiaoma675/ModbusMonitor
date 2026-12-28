using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed class AlarmEngine
{
    private readonly List<AlarmRuleConfig> _rules;
    private readonly Dictionary<string, bool> _active = new();

    public event Action<AlarmEvent>? AlarmRaised;

    public AlarmEngine(List<AlarmRuleConfig> rules)
    {
        _rules = rules;
    }

    public void OnSample(Sample s)
    {
        foreach (var r in _rules)
        {
            if (r.DeviceId != s.DeviceId || r.TagId != s.TagId) continue;
            if (s.Quality != Quality.Good) continue;

            var condition = r.Condition switch
            {
                ">" => s.Value > r.Threshold,
                "<" => s.Value < r.Threshold,
                ">=" => s.Value >= r.Threshold,
                "<=" => s.Value <= r.Threshold,
                _ => false
            };

            var isActive = _active.TryGetValue(r.Id, out var a) && a;

            if (condition && !isActive)
            {
                _active[r.Id] = true;
                AlarmRaised?.Invoke(new AlarmEvent
                {
                    RuleId = r.Id,
                    Message = string.IsNullOrEmpty(r.Message)
                        ? $"{r.DeviceId}.{r.TagId} {r.Condition} {r.Threshold}"
                        : r.Message,
                    Severity = r.Severity,
                    Timestamp = DateTime.Now,
                    IsActive = true
                });
            }
            else if (!condition && isActive)
            {
                var cleared = r.Condition switch
                {
                    ">" => s.Value <= r.Threshold - r.Hysteresis,
                    "<" => s.Value >= r.Threshold + r.Hysteresis,
                    ">=" => s.Value < r.Threshold - r.Hysteresis,
                    "<=" => s.Value > r.Threshold + r.Hysteresis,
                    _ => true
                };

                if (cleared) _active[r.Id] = false;
            }
        }
    }

    public void UpdateThreshold(string ruleId, double threshold)
    {
        var r = _rules.FirstOrDefault(x => x.Id == ruleId);
        if (r is not null) r.Threshold = threshold;
    }
}