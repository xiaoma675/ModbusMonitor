namespace ModbusMonitor.Models;

public enum ModbusMode { Tcp, Rtu }
public enum RegisterKind { Holding, Input, Coil, DiscreteInput }
public enum TagDataType { Bool, UInt16, Int16, UInt32, Int32, Float32, Float64 }
public enum ByteOrder { ABCD, CDAB, BADC, DCBA }
public enum Quality { Good, Uncertain, Bad }
public enum ConnectionMode { Shared, Dedicated }
public enum AlarmSeverity { Info, Warning, Critical }
public enum DeviceState { Disconnected, Connecting, Connected, Degraded, Reconnecting, Faulted }

public class AppConfig
{
    public List<DeviceConfig> Devices { get; set; } = new();
    public DashboardConfig Dashboard { get; set; } = new();
    public List<AlarmRuleConfig> AlarmRules { get; set; } = new();
    public List<ControlConfig> Controls { get; set; } = new();
}

public class DashboardConfig
{
    public List<RealtimeTagConfig> RealtimeTags { get; set; } = new();
    public TrendTagConfig TrendTags { get; set; } = new();
    public List<PowerSegmentConfig> PowerSegments { get; set; } = new();
    public double DefaultPollIntervalSec { get; set; } = 1.0;
    public double TempLimit { get; set; } = 80.0;
    public double PressureLimit { get; set; } = 20.0;
    public string TempRuleId { get; set; } = "";
    public string PressureRuleId { get; set; } = "";
}

public class RealtimeTagConfig
{
    public string Label { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string TagId { get; set; } = "";
    public string Format { get; set; } = "0.00";
}

public class TrendTagConfig
{
    public string TemperatureDevice { get; set; } = "";
    public string TemperatureTag { get; set; } = "";
    public string PressureDevice { get; set; } = "";
    public string PressureTag { get; set; } = "";
    public string FlowDevice { get; set; } = "";
    public string FlowTag { get; set; } = "";
}

public class PowerSegmentConfig
{
    public string Name { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string TagId { get; set; } = "";
    public string ColorHex { get; set; } = "#00A8FF";
}

public class DeviceConfig
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public ModbusMode Mode { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 502;
    public string? ComPort { get; set; }
    public int BaudRate { get; set; } = 9600;
    public byte SlaveId { get; set; } = 1;
    public int PollIntervalMs { get; set; } = 500;
    public ConnectionMode ConnectionMode { get; set; } = ConnectionMode.Shared;
    public int RequestTimeoutMs { get; set; } = 2000;
    public int MaxConsecutiveFailures { get; set; } = 5;
    public List<TagConfig> Tags { get; set; } = new();
}

public class TagConfig
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public RegisterKind Kind { get; set; } = RegisterKind.Holding;
    public ushort Address { get; set; }
    public TagDataType DataType { get; set; } = TagDataType.UInt16;
    public ByteOrder ByteOrder { get; set; } = ByteOrder.ABCD;
    public double? Scale { get; set; }
    public double? Offset { get; set; }
    public string? Unit { get; set; }
}

public class AlarmRuleConfig
{
    public string Id { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string TagId { get; set; } = "";
    public string Condition { get; set; } = ">";
    public double Threshold { get; set; }
    public double Hysteresis { get; set; }
    public AlarmSeverity Severity { get; set; } = AlarmSeverity.Warning;
    public string Message { get; set; } = "";
    public int OnDelayMs { get; set; }
    public int OffDelayMs { get; set; }
}

public class ControlConfig
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public RegisterKind Kind { get; set; } = RegisterKind.Coil;
    public ushort Address { get; set; }
    public bool Value { get; set; }
    public string ColorHex { get; set; } = "#10D18A";
}

public record Sample
{
    public string DeviceId { get; init; } = "";
    public string TagId { get; init; } = "";
    public double Value { get; init; }
    public long TimestampMs { get; init; }
    public Quality Quality { get; init; } = Quality.Good;
}

public class DeviceStats
{
    public long TotalRequests { get; set; }
    public long FailedRequests { get; set; }
    public long Reconnects { get; set; }
    public long SamplesOut { get; set; }
    public double AvgLatencyMs { get; set; }
    public DateTime? LastSuccessUtc { get; set; }
    public int ConsecutiveFailures { get; set; }
    public DeviceState State { get; set; } = DeviceState.Disconnected;
    public string? LastError { get; set; }
}

public class AlarmEvent
{
    public string RuleId { get; init; } = "";
    public string Message { get; init; } = "";
    public AlarmSeverity Severity { get; init; }
    public DateTime Timestamp { get; init; }
    public bool IsActive { get; set; } = true;
}