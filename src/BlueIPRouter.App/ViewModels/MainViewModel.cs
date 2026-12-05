using System.Collections.ObjectModel;
using System.Windows.Media;
using BlueIPRouter.App.Services;
using BlueIPRouter.Core.Models;
using BlueIPRouter.Core.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BlueIPRouter.App.ViewModels;

public sealed class InterfaceTrafficItem
{
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public double RxKBps { get; set; }
    public double TxKBps { get; set; }
    public double TotalRxMB { get; set; }
    public double TotalTxMB { get; set; }
}

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty] private string _selectedPage = "Dashboard";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _busyText = string.Empty;
    [ObservableProperty] private string? _bannerMessage;
    [ObservableProperty] private bool _isBannerError;

    // Network snapshot
    [ObservableProperty] private string _publicIp = "Checking...";
    [ObservableProperty] private string _publicLocation = "—";
    [ObservableProperty] private string _publicIsp = "—";
    [ObservableProperty] private string _internetVia = "Detecting...";
    [ObservableProperty] private string _primaryGateway = "—";
    [ObservableProperty] private string _updatedTime = "Never";

    // Service status
    [ObservableProperty] private bool _serviceInstalled;
    [ObservableProperty] private bool _serviceRunning;
    [ObservableProperty] private string _serviceStatusText = "Service not installed";
    [ObservableProperty] private Brush _serviceStatusBrush = Brushes.Gray;
    [ObservableProperty] private bool _killSwitchArmed;

    // Pending changes
    [ObservableProperty] private int _pendingCount;
    [ObservableProperty] private bool _hasPending;
    [ObservableProperty] private string _applyButtonText = "Applied";

    // Collections
    public ObservableCollection<RouteRule> DraftRules { get; } = [];
    public ObservableCollection<BlockEntry> DraftBlockList { get; } = [];
    public ObservableCollection<NetworkProfile> Profiles { get; } = [];
    public ObservableCollection<InterfaceSnapshot> Interfaces { get; } = [];
    public ObservableCollection<RouteEntry> RoutingTable { get; } = [];
    public ObservableCollection<LiveConnection> Connections { get; } = [];
    public ObservableCollection<InterfaceTrafficItem> TrafficItems { get; } = [];
    public ObservableCollection<SpeedTestResult> SpeedTestHistory { get; } = [];
    public ObservableCollection<NrptRuleInfo> NrptRules { get; } = [];
    public ObservableCollection<BirEvent> Events { get; } = [];

    [ObservableProperty] private KillSwitchConfig _draftKillSwitch = new();
    [ObservableProperty] private AutomationConfig _draftAutomation = new();
    [ObservableProperty] private HelperStatus _helperStatus = new();

    private List<RouteRule> _appliedRules = [];
    private KillSwitchConfig _appliedKillSwitch = new();
    private List<BlockEntry> _appliedBlockList = [];
    private readonly Dictionary<string, (ulong Rx, ulong Tx, DateTime At)> _lastTraffic = [];

    public MainViewModel()
    {
        LoadDrafts();
    }

    private void LoadDrafts()
    {
        var rules = BirJson.Load<List<RouteRule>>(BirPaths.DraftRulesPath)
                    ?? BirJson.Load<List<RouteRule>>(BirPaths.PersistentRulesPath)
                    ?? [];
        DraftRules.Clear();
        foreach (var r in rules) DraftRules.Add(r);

        var blocks = BirJson.Load<List<BlockEntry>>(BirPaths.DraftBlockListPath)
                     ?? BirJson.Load<List<BlockEntry>>(BirPaths.BlockListPath)
                     ?? [];
        DraftBlockList.Clear();
        foreach (var b in blocks) DraftBlockList.Add(b);

        var profiles = BirJson.Load<List<NetworkProfile>>(BirPaths.ProfilesPath) ?? [];
        Profiles.Clear();
        foreach (var p in profiles) Profiles.Add(p);

        DraftKillSwitch = BirJson.Load<KillSwitchConfig>(BirPaths.DraftKillSwitchPath)
                          ?? BirJson.Load<KillSwitchConfig>(BirPaths.KillSwitchConfigPath)
                          ?? new KillSwitchConfig();

        DraftAutomation = BirJson.Load<AutomationConfig>(BirPaths.AutomationPath) ?? new AutomationConfig();

        var stHist = BirJson.Load<List<SpeedTestResult>>(BirPaths.SpeedTestHistoryPath) ?? [];
        SpeedTestHistory.Clear();
        foreach (var s in stHist) SpeedTestHistory.Add(s);
    }

    public void SaveDrafts()
    {
        BirJson.Save(BirPaths.DraftRulesPath, DraftRules.ToList());
        BirJson.Save(BirPaths.DraftBlockListPath, DraftBlockList.ToList());
        BirJson.Save(BirPaths.DraftKillSwitchPath, DraftKillSwitch);
        BirJson.Save(BirPaths.ProfilesPath, Profiles.ToList());
        BirJson.Save(BirPaths.AutomationPath, DraftAutomation);
        RecalculatePending();
    }

    public void RecalculatePending()
    {
        int diff = 0;
        var appliedById = _appliedRules.ToDictionary(r => r.Id);
        foreach (var r in DraftRules)
        {
            if (!appliedById.TryGetValue(r.Id, out var a) || !r.SameContent(a))
                diff++;
        }
        foreach (var a in _appliedRules)
        {
            if (DraftRules.All(r => r.Id != a.Id))
                diff++;
        }

        if (DraftKillSwitch.Enabled != _appliedKillSwitch.Enabled ||
            DraftKillSwitch.Mode != _appliedKillSwitch.Mode ||
            !DraftKillSwitch.Interfaces.SequenceEqual(_appliedKillSwitch.Interfaces))
        {
            diff++;
        }

        if (DraftBlockList.Count != _appliedBlockList.Count ||
            DraftBlockList.Zip(_appliedBlockList, (a, b) => a.Value != b.Value || a.Enabled != b.Enabled).Any(x => x))
        {
            diff++;
        }

        PendingCount = diff;
        HasPending = diff > 0;
        ApplyButtonText = diff > 0 ? $"Apply {diff} Change{(diff == 1 ? "" : "s")}" : "Applied";
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsBusy = true;
        BusyText = "Refreshing network state...";
        try
        {
            var (installed, running, label) = ServiceClient.GetServiceState();
            ServiceInstalled = installed;
            ServiceRunning = running;
            ServiceStatusText = label;
            ServiceStatusBrush = running ? Brushes.LimeGreen : (installed ? Brushes.Goldenrod : Brushes.Gray);

            var interfaces = await Task.Run(Win32Interfaces.GetSnapshot);
            Interfaces.Clear();
            foreach (var iface in interfaces.OrderByDescending(i => i.IsUp).ThenBy(i => i.Name))
                Interfaces.Add(iface);

            UpdateTrafficStats(interfaces);

            var routes = await Task.Run(() => Win32Routing.GetRoutingTable(interfaces));
            RoutingTable.Clear();
            foreach (var r in routes) RoutingTable.Add(r);

            var conns = await Task.Run(() => Win32Connections.GetTcpConnections(interfaces));
            Connections.Clear();
            foreach (var c in conns) Connections.Add(c);

            var nrpt = await Task.Run(Win32DnsAndAdapters.GetNrptRules);
            NrptRules.Clear();
            foreach (var n in nrpt) NrptRules.Add(n);

            var best = await Task.Run(() => Win32Routing.LookupBestRoute("1.1.1.1", interfaces));
            if (best is not null)
            {
                InternetVia = $"Internet via {best.InterfaceName}";
                PrimaryGateway = best.Gateway ?? "Direct";
            }

            if (running)
            {
                var resp = await ServiceClient.SendAsync(new IpcRequest { Command = IpcCommandType.GetStatus });
                if (resp.Ok && resp.Status is not null)
                {
                    HelperStatus = resp.Status;
                    KillSwitchArmed = resp.Status.KillSwitch.Active;
                }

                var evResp = await ServiceClient.SendAsync(new IpcRequest { Command = IpcCommandType.GetEvents });
                if (evResp.Ok && evResp.Events is not null)
                {
                    Events.Clear();
                    foreach (var ev in evResp.Events) Events.Add(ev);
                }
            }

            _appliedRules = BirJson.Load<List<RouteRule>>(BirPaths.PersistentRulesPath) ?? [];
            _appliedKillSwitch = BirJson.Load<KillSwitchConfig>(BirPaths.KillSwitchConfigPath) ?? new KillSwitchConfig();
            _appliedBlockList = BirJson.Load<List<BlockEntry>>(BirPaths.BlockListPath) ?? [];
            RecalculatePending();

            var ipInfo = await ServiceClient.FetchPublicIpAsync();
            if (ipInfo is not null)
            {
                PublicIp = ipInfo.Ip;
                PublicLocation = string.Join(", ", new[] { ipInfo.City, ipInfo.Country }.Where(s => !string.IsNullOrEmpty(s)));
                if (string.IsNullOrEmpty(PublicLocation)) PublicLocation = "—";
                PublicIsp = ipInfo.Org ?? "—";
            }

            UpdatedTime = DateTime.Now.ToString("HH:mm:ss");
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
        }
    }

    private void UpdateTrafficStats(List<InterfaceSnapshot> interfaces)
    {
        var now = DateTime.UtcNow;
        TrafficItems.Clear();
        foreach (var iface in interfaces.Where(i => i.IsUp && !i.IsLoopback))
        {
            double rxKBps = 0, txKBps = 0;
            if (_lastTraffic.TryGetValue(iface.Name, out var prev))
            {
                var secs = Math.Max(0.5, (now - prev.At).TotalSeconds);
                if (iface.RxBytes >= prev.Rx) rxKBps = (iface.RxBytes - prev.Rx) / 1024.0 / secs;
                if (iface.TxBytes >= prev.Tx) txKBps = (iface.TxBytes - prev.Tx) / 1024.0 / secs;
            }
            _lastTraffic[iface.Name] = (iface.RxBytes, iface.TxBytes, now);

            TrafficItems.Add(new InterfaceTrafficItem
            {
                Name = iface.Name,
                Kind = iface.Kind.ToString(),
                RxKBps = Math.Round(rxKBps, 1),
                TxKBps = Math.Round(txKBps, 1),
                TotalRxMB = Math.Round(iface.RxBytes / (1024.0 * 1024.0), 2),
                TotalTxMB = Math.Round(iface.TxBytes / (1024.0 * 1024.0), 2)
            });
        }
    }

    [RelayCommand]
    public async Task ApplyAsync()
    {
        SaveDrafts();
        if (!ServiceRunning)
        {
            BannerMessage = "Background service is not running. Go to Service tab to install and start it.";
            IsBannerError = true;
            return;
        }

        IsBusy = true;
        BusyText = "Applying routes and firewall rules...";
        BannerMessage = null;
        try
        {
            var resp = await ServiceClient.SendAsync(new IpcRequest
            {
                Command = IpcCommandType.Apply,
                Rules = DraftRules.ToList(),
                KillSwitch = DraftKillSwitch,
                BlockList = DraftBlockList.ToList(),
                Automation = DraftAutomation
            });

            if (!resp.Ok)
            {
                BannerMessage = resp.Error ?? "Failed to apply changes.";
                IsBannerError = true;
                return;
            }

            if (resp.Status is not null)
            {
                HelperStatus = resp.Status;
                KillSwitchArmed = resp.Status.KillSwitch.Active;
                if (resp.Status.Errors.Count > 0)
                {
                    BannerMessage = string.Join("; ", resp.Status.Errors.Take(3));
                    IsBannerError = true;
                }
                else
                {
                    BannerMessage = $"Applied {resp.Status.AppliedRoutes.Count} routes successfully.";
                    IsBannerError = false;
                }
            }

            await RefreshAsync();
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
        }
    }

    public void AddSpeedTestResult(SpeedTestResult res)
    {
        SpeedTestHistory.Insert(0, res);
        while (SpeedTestHistory.Count > 30) SpeedTestHistory.RemoveAt(SpeedTestHistory.Count - 1);
        BirJson.Save(BirPaths.SpeedTestHistoryPath, SpeedTestHistory.ToList());
    }
}
