namespace BlueIPRouter.Core.Models;

public sealed class NetworkProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Default";
    public List<Guid> ActiveRuleIds { get; set; } = [];
    public string? AutoSwitchGateway { get; set; }
    public bool? KillSwitchEnabledOverride { get; set; }
    public bool IsActive { get; set; }
}

public enum AutomationTriggerKind
{
    VpnConnected,
    VpnDisconnected,
    NetworkChanged,
    InterfaceUp,
    InterfaceDown
}

public enum AutomationActionKind
{
    ArmKillSwitch,
    DisarmKillSwitch,
    SwitchProfile,
    RelearnVpnServers
}

public sealed class AutomationRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public AutomationTriggerKind Trigger { get; set; } = AutomationTriggerKind.VpnDisconnected;
    public string? TargetInterface { get; set; }
    public AutomationActionKind Action { get; set; } = AutomationActionKind.ArmKillSwitch;
    public Guid? TargetProfileId { get; set; }
}

public sealed class AutomationConfig
{
    public bool Enabled { get; set; } = true;
    public List<AutomationRule> Rules { get; set; } = [];
}

public sealed class BirEvent
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Category { get; set; } = "System";
    public string Message { get; set; } = string.Empty;
    public bool IsError { get; set; }
}

public sealed class SpeedTestResult
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string InterfaceName { get; set; } = "Default";
    public string? PublicIp { get; set; }
    public double DownloadMbps { get; set; }
    public double UploadMbps { get; set; }
    public double IdlePingMs { get; set; }
    public double JitterMs { get; set; }
    public double LoadedPingMs { get; set; }
}

public sealed class TrafficSample
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public double RxBytesPerSec { get; set; }
    public double TxBytesPerSec { get; set; }
}

public sealed class TrafficHistoryStore
{
    public Dictionary<string, List<TrafficSample>> ByInterface { get; set; } = [];
}

public sealed class NrptRuleInfo
{
    public string Name { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public string NameServers { get; set; } = string.Empty;
}

public sealed class BackupBundle
{
    public string Version { get; set; } = BirPaths.AppVersion;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<RouteRule> Rules { get; set; } = [];
    public KillSwitchConfig KillSwitch { get; set; } = new();
    public List<BlockEntry> BlockList { get; set; } = [];
    public List<NetworkProfile> Profiles { get; set; } = [];
    public AutomationConfig Automation { get; set; } = new();
}

public sealed class AppSettings
{
    public bool SetupCompleted { get; set; }
    public bool OpenAtLogin { get; set; }
}
