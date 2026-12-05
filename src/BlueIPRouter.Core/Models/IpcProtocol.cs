using System.Text.Json;

namespace BlueIPRouter.Core.Models;

public enum IpcCommandType
{
    GetStatus,
    Apply,
    RemoveAll,
    KillSwitchOff,
    DetectVpn,
    FlushDns,
    SetAdapterState,
    RenewDhcp,
    SetMtu,
    AddNrptRule,
    RemoveNrptRule,
    GetEvents,
    ClearEvents
}

public sealed class IpcRequest
{
    public IpcCommandType Command { get; set; }
    public List<RouteRule>? Rules { get; set; }
    public KillSwitchConfig? KillSwitch { get; set; }
    public List<BlockEntry>? BlockList { get; set; }
    public AutomationConfig? Automation { get; set; }
    public string? InterfaceName { get; set; }
    public bool? AdapterEnable { get; set; }
    public int? Mtu { get; set; }
    public string? Domain { get; set; }
    public string? DnsServers { get; set; }
}

public sealed class HelperStatus
{
    public string Version { get; set; } = BirPaths.AppVersion;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<ManagedRoute> AppliedRoutes { get; set; } = [];
    public Dictionary<Guid, RuleStatus> RuleStatuses { get; set; } = [];
    public KillSwitchStatus KillSwitch { get; set; } = new();
    public BlockListStatus BlockList { get; set; } = new();
    public List<string> Errors { get; set; } = [];
}

public sealed class IpcResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string? Message { get; set; }
    public HelperStatus? Status { get; set; }
    public List<BirEvent>? Events { get; set; }
}

public static class BirJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static T? Load<T>(string path)
    {
        if (!File.Exists(path)) return default;
        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch
        {
            return default;
        }
    }

    public static void Save<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }
}
