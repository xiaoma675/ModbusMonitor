using System.Text.Json;
using System.Text.Json.Serialization;
using ModbusMonitor.Models;
using System.IO;
using System.Linq;
namespace ModbusMonitor.Services;

public static class ConfigLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static AppConfig Load(string? path = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(path)) candidates.Add(path);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "devices.json"));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "devices.json"));

        var file = candidates.FirstOrDefault(File.Exists);
        if (file is null) return new AppConfig();

        var json = File.ReadAllText(file);
        if (string.IsNullOrWhiteSpace(json)) return new AppConfig();

        var cfg = JsonSerializer.Deserialize<AppConfig>(json, Options) ?? new AppConfig();

        cfg.Devices = cfg.Devices
            .Where(d => !string.IsNullOrWhiteSpace(d.Id) && d.Tags.Count > 0)
            .ToList();

        foreach (var d in cfg.Devices)
        {
            d.Tags = d.Tags.Where(t => !string.IsNullOrWhiteSpace(t.Id)).ToList();
            d.PollIntervalMs = Math.Max(100, d.PollIntervalMs);
            d.RequestTimeoutMs = Math.Max(200, d.RequestTimeoutMs);
        }

        return cfg;
    }
}