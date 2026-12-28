using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ModbusMonitor.Controls;
using ModbusMonitor.Models;
using ModbusMonitor.Services;
using ScottPlot.WPF;
using SkiaSharp;

namespace ModbusMonitor.ViewModels;

public partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly AppConfig _cfg;
    private readonly TelemetryHub _hub;
    private readonly TagValueStore _store = new();
    private readonly AlarmEngine _alarmEngine;
    private readonly SqliteHistoryStore _historyStore;
    private readonly HistoryWriter _historyWriter;
    private readonly CancellationTokenSource _cts = new();

    private AcquisitionHost? _host;
    private Task? _realtimeTask;
    private long _sampleCount;
    private DateTime _startTime = DateTime.Now;
    private DateTime _lastCpuSample = DateTime.MinValue;
    private TimeSpan _lastCpuTime;
    private DateTime _lastDeviceRefresh = DateTime.MinValue;
    private DateTime _lastSystemRefresh = DateTime.MinValue;

    private readonly Dictionary<string, DeviceState> _lastStates = new();
    private readonly SlidingWindow _tempWin = new(2000);
    private readonly SlidingWindow _pressWin = new(2000);
    private readonly SlidingWindow _flowWin = new(2000);

    private WpfPlot? _tempPlot, _pressPlot, _flowPlot;
    private DonutChart? _donut;

    public ObservableCollection<DeviceStatusVm> Devices { get; } = new();
    public ObservableCollection<RealtimeTagVm> RealtimeItems { get; } = new();
    public ObservableCollection<AlarmVm> Alarms { get; } = new();
    public ObservableCollection<ControlCommandVm> Controls { get; } = new();

    [ObservableProperty] private string clockText = "";
    [ObservableProperty] private bool isMonitoring;
    [ObservableProperty] private string footerStatus = "监控已停止";
    [ObservableProperty] private double cpuUsage;
    [ObservableProperty] private double memoryUsage;
    [ObservableProperty] private string networkLatencyText = "网络延迟: --";
    [ObservableProperty] private string connectedDevicesText = "连接设备: 0/0";
    [ObservableProperty] private string uptimeText = "运行时间: 00:00:00";
    [ObservableProperty] private string dataPointCountText = "数据点: 0";
    [ObservableProperty] private bool canControl;
    [ObservableProperty] private double tempLimit;
    [ObservableProperty] private double pressureLimit;
    [ObservableProperty] private double pollIntervalSec;

    public MainViewModel()
    {
        _cfg = ConfigLoader.Load();
        _hub = new TelemetryHub();
        _alarmEngine = new AlarmEngine(_cfg.AlarmRules);
        _alarmEngine.AlarmRaised += OnAlarmRaised;

        _historyStore = new SqliteHistoryStore("history.db");
        _historyWriter = new HistoryWriter(_hub.History, _historyStore);

        BuildDevices();
        BuildRealtimeItems();
        BuildControls();

        TempLimit = _cfg.Dashboard.TempLimit;
        PressureLimit = _cfg.Dashboard.PressureLimit;
        PollIntervalSec = _cfg.Dashboard.DefaultPollIntervalSec > 0
            ? _cfg.Dashboard.DefaultPollIntervalSec
            : 5;

        _realtimeTask = Task.Run(ConsumeRealtimeAsync);
    }

    public async Task InitializeAsync()
    {
        await _historyStore.InitAsync();
        _historyWriter.Start();
        UpdateDeviceStates();
    }

    private void BuildDevices()
    {
        Devices.Clear();
        foreach (var d in _cfg.Devices)
        {
            var vm = new DeviceStatusVm(d.Id, d.Name);
            Devices.Add(vm);
            _lastStates[d.Id] = DeviceState.Disconnected;
        }
    }

    private void BuildRealtimeItems()
    {
        RealtimeItems.Clear();
        foreach (var t in _cfg.Dashboard.RealtimeTags)
            RealtimeItems.Add(new RealtimeTagVm(t.Label, t.DeviceId, t.TagId, t.Format));
    }

    private void BuildControls()
    {
        Controls.Clear();
        foreach (var c in _cfg.Controls)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c.ColorHex)!);
            var cmd = new AsyncRelayCommand(async () =>
            {
                if (_host is null) return;
                try
                {
                    await _host.WriteControlAsync(c, _cts.Token);
                    AddAlarm($"控制成功: {c.Label}", AlarmSeverity.Info);
                }
                catch (Exception ex)
                {
                    AddAlarm($"控制失败: {c.Label} - {ex.Message}", AlarmSeverity.Critical);
                }
            });
            Controls.Add(new ControlCommandVm(c.Label, brush, cmd));
        }
    }

    public void AttachPlots(WpfPlot tempPlot, WpfPlot pressPlot, WpfPlot flowPlot, DonutChart donut)
    {
        _tempPlot = tempPlot;
        _pressPlot = pressPlot;
        _flowPlot = flowPlot;
        _donut = donut;

        TrendTheme.Init(tempPlot, "温度 (°C)", "#00A8FF");
        TrendTheme.Init(pressPlot, "压力 (bar)", "#10D18A");
        TrendTheme.Init(flowPlot, "流量 (m³/h)", "#FFA500");
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (IsMonitoring) return;
        IsMonitoring = true;
        FooterStatus = "监控已启动";
        CanControl = true;
        _startTime = DateTime.Now;

        _host = new AcquisitionHost(_cfg, _hub.Input);
        await _host.StartAsync(_cts.Token);
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        if (!IsMonitoring) return;
        IsMonitoring = false;
        CanControl = false;
        FooterStatus = "监控已停止";

        if (_host is not null)
        {
            await _host.DisposeAsync();
            _host = null;
        }

        UpdateDeviceStates();
    }

    [RelayCommand]
    private void ApplySettings()
    {
        if (!string.IsNullOrEmpty(_cfg.Dashboard.TempRuleId))
            _alarmEngine.UpdateThreshold(_cfg.Dashboard.TempRuleId, TempLimit);
        if (!string.IsNullOrEmpty(_cfg.Dashboard.PressureRuleId))
            _alarmEngine.UpdateThreshold(_cfg.Dashboard.PressureRuleId, PressureLimit);

        foreach (var d in _cfg.Devices)
            d.PollIntervalMs = (int)(PollIntervalSec * 1000);

        AddAlarm("设置已应用", AlarmSeverity.Info);
    }

    [RelayCommand]
    private void Export()
    {
        var lines = new List<string> { "DeviceId,TagId,Value,TimestampMs" };
        foreach (var item in RealtimeItems)
        {
            var s = _store.Get(item.DeviceId, item.TagId);
            if (s is not null)
                lines.Add($"{s.DeviceId},{s.TagId},{s.Value},{s.TimestampMs}");
        }
        File.WriteAllLines($"export_{DateTime.Now:yyyyMMdd_HHmmss}.csv", lines);
        AddAlarm("数据已导出", AlarmSeverity.Info);
    }

    private async Task ConsumeRealtimeAsync()
    {
        try
        {
            await foreach (var s in _hub.Realtime.ReadAllAsync(_cts.Token))
            {
                Interlocked.Increment(ref _sampleCount);
                _store.Update(s);
                _alarmEngine.OnSample(s);

                var tt = _cfg.Dashboard.TrendTags;
                if (s.DeviceId == tt.TemperatureDevice && s.TagId == tt.TemperatureTag)
                    _tempWin.Append(s.Value, s.TimestampMs);
                else if (s.DeviceId == tt.PressureDevice && s.TagId == tt.PressureTag)
                    _pressWin.Append(s.Value, s.TimestampMs);
                else if (s.DeviceId == tt.FlowDevice && s.TagId == tt.FlowTag)
                    _flowWin.Append(s.Value, s.TimestampMs);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void OnAlarmRaised(AlarmEvent ev)
        => Application.Current?.Dispatcher.BeginInvoke(() => AddAlarm(ev.Message, ev.Severity));

    private void AddAlarm(string message, AlarmSeverity severity)
    {
        Alarms.Insert(0, new AlarmVm(message, severity, DateTime.Now));
        while (Alarms.Count > 200) Alarms.RemoveAt(Alarms.Count - 1);
    }

    public void Tick()
    {
        ClockText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

        UpdateRealtimeValues();
        UpdateCharts();

        if ((DateTime.Now - _lastDeviceRefresh).TotalMilliseconds >= 500)
        {
            _lastDeviceRefresh = DateTime.Now;
            UpdateDeviceStates();
            UpdateDonut();
        }

        if ((DateTime.Now - _lastSystemRefresh).TotalMilliseconds >= 1000)
        {
            _lastSystemRefresh = DateTime.Now;
            UpdateSystemInfo();
        }

        DataPointCountText = $"数据点: {Interlocked.Read(ref _sampleCount)}";
    }

    private void UpdateRealtimeValues()
    {
        foreach (var item in RealtimeItems)
        {
            var s = _store.Get(item.DeviceId, item.TagId);
            if (s is null)
            {
                item.DisplayValue = "--";
                continue;
            }

            if (_host is not null && _host.Sessions.TryGetValue(item.DeviceId, out var session))
            {
                var st = session.Stats.State;
                if (st is DeviceState.Disconnected or DeviceState.Reconnecting or DeviceState.Faulted)
                {
                    item.DisplayValue = "--";
                    continue;
                }
            }

            item.DisplayValue = s.Value.ToString(item.Format);
        }
    }

    private void UpdateCharts()
    {
        UpdatePlot(_tempWin, _tempPlot, "#00A8FF");
        UpdatePlot(_pressWin, _pressPlot, "#10D18A");
        UpdatePlot(_flowWin, _flowPlot, "#FFA500");
    }

    private static void UpdatePlot(SlidingWindow win, WpfPlot? plot, string hex)
    {
        if (plot is null || win.Count == 0) return;

        var (values, xs) = win.ToArrays();

        plot.Plot.Clear();
        var sc = plot.Plot.Add.Scatter(xs, values);
        sc.Color = ScottPlot.Color.FromHex(hex);
        sc.LineWidth = 2f;
        plot.Plot.Axes.AutoScale();
        plot.Refresh();
    }

    private void UpdateDeviceStates()
    {
        if (_host is null)
        {
            foreach (var vm in Devices) vm.SetState(DeviceState.Disconnected);
            return;
        }

        foreach (var vm in Devices)
        {
            if (!_host.Sessions.TryGetValue(vm.Id, out var session)) continue;

            var state = session.Stats.State;
            vm.SetState(state);

            if (_lastStates.TryGetValue(vm.Id, out var prev) && prev != state)
            {
                if (state == DeviceState.Reconnecting)
                    AddAlarm($"设备 {vm.Name} 通信故障，正在重连", AlarmSeverity.Warning);
                else if (state == DeviceState.Connected && prev != DeviceState.Connected)
                    AddAlarm($"设备 {vm.Name} 已恢复连接", AlarmSeverity.Info);
            }

            _lastStates[vm.Id] = state;
        }
    }

    private void UpdateDonut()
    {
        if (_donut is null) return;

        var segments = new List<DonutSegment>();
        foreach (var seg in _cfg.Dashboard.PowerSegments)
        {
            var s = _store.Get(seg.DeviceId, seg.TagId);
            if (s is null) { _donut.SetSegments(Array.Empty<DonutSegment>()); return; }
            segments.Add(new DonutSegment(seg.Name, s.Value, SKColor.Parse(seg.ColorHex)));
        }

        _donut.SetSegments(segments);
    }

    private void UpdateSystemInfo()
    {
        var proc = Process.GetCurrentProcess();
        var now = DateTime.Now;
        var cpuTime = proc.TotalProcessorTime;

        if (_lastCpuSample != DateTime.MinValue)
        {
            var elapsed = (now - _lastCpuSample).TotalMilliseconds;
            if (elapsed > 0)
            {
                var used = (cpuTime - _lastCpuTime).TotalMilliseconds;
                CpuUsage = Math.Clamp(used / (elapsed * Environment.ProcessorCount) * 100, 0, 100);
            }
        }

        _lastCpuSample = now;
        _lastCpuTime = cpuTime;

        var totalMem = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        MemoryUsage = totalMem > 0 ? proc.WorkingSet64 * 100.0 / totalMem : 0;

        if (_host is not null)
        {
            var sessions = _host.Sessions.Values.ToList();
            var connected = sessions.Count(s => s.Stats.State == DeviceState.Connected);
            ConnectedDevicesText = $"连接设备: {connected}/{sessions.Count}";

            var latencies = sessions.Where(s => s.Stats.AvgLatencyMs > 0).Select(s => s.Stats.AvgLatencyMs).ToList();
            NetworkLatencyText = latencies.Count > 0
                ? $"网络延迟: {latencies.Average():0}ms"
                : "网络延迟: --";
        }
        else
        {
            ConnectedDevicesText = $"连接设备: 0/{Devices.Count}";
            NetworkLatencyText = "网络延迟: --";
        }

        UptimeText = $"运行时间: {DateTime.Now - _startTime:hh\\:mm\\:ss}";
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_host is not null) { await _host.DisposeAsync(); _host = null; }
        if (_realtimeTask is not null) { try { await _realtimeTask; } catch { } }
        await _hub.DisposeAsync();
        await _historyWriter.DisposeAsync();
        _cts.Dispose();
    }
}

public partial class DeviceStatusVm : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    [ObservableProperty] private DeviceState state;

    public string StateText => State switch
    {
        DeviceState.Connected => "运行",
        DeviceState.Degraded => "待机",
        DeviceState.Reconnecting => "故障",
        DeviceState.Disconnected => "关闭",
        DeviceState.Connecting => "连接中",
        _ => "未知"
    };

    public Brush StateBrush => State switch
    {
        DeviceState.Connected => new SolidColorBrush(Color.FromRgb(0x10, 0xD1, 0x8A)),
        DeviceState.Degraded => new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00)),
        DeviceState.Reconnecting => new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4F)),
        DeviceState.Disconnected => new SolidColorBrush(Color.FromRgb(0x8B, 0x9A, 0xA8)),
        _ => new SolidColorBrush(Color.FromRgb(0x8F, 0xAA, 0xBF))
    };

    public DeviceStatusVm(string id, string name) { Id = id; Name = name; }

    public void SetState(DeviceState s)
    {
        if (State == s) return;
        State = s;
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(StateBrush));
    }
}

public partial class RealtimeTagVm : ObservableObject
{
    public string Label { get; }
    public string DeviceId { get; }
    public string TagId { get; }
    public string Format { get; }
    [ObservableProperty] private string displayValue = "--";

    public RealtimeTagVm(string label, string deviceId, string tagId, string format)
    {
        Label = label; DeviceId = deviceId; TagId = tagId; Format = format;
    }
}

public class AlarmVm
{
    public string Message { get; }
    public string TimeText { get; }
    public Brush SeverityBrush { get; }

    public AlarmVm(string message, AlarmSeverity severity, DateTime time)
    {
        Message = message;
        TimeText = time.ToString("HH:mm:ss");
        SeverityBrush = severity switch
        {
            AlarmSeverity.Critical => new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4F)),
            AlarmSeverity.Warning => new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00)),
            _ => new SolidColorBrush(Color.FromRgb(0x00, 0xA8, 0xFF))
        };
    }
}

public class ControlCommandVm
{
    public string Label { get; }
    public Brush Background { get; }
    public IAsyncRelayCommand Command { get; }
    public ControlCommandVm(string label, Brush background, IAsyncRelayCommand command)
    { Label = label; Background = background; Command = command; }
}