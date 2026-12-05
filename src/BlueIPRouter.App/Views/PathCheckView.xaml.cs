using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Routing;

namespace BlueIPRouter.App.Views;

public partial class PathCheckView : UserControl
{
    private readonly MainViewModel _vm;

    public PathCheckView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        var query = QueryBox.Text.Trim();
        if (string.IsNullOrEmpty(query)) return;
        int port = int.TryParse(PortBox.Text, out var p) ? p : 443;

        CheckBtn.IsEnabled = false;
        DnsResultText.Text = "Resolving...";
        TraceOutputBox.Text = "Running traceroute...";

        try
        {
            var res = await PathChecker.CheckAsync(query, _vm.Interfaces.ToList(), _vm.HelperStatus, port);
            DnsResultText.Text = res.ResolvedIps.Count > 0
                ? $"DNS: {string.Join(", ", res.ResolvedIps)}"
                : "DNS: Could not resolve.";

            RouteResultText.Text = res.Route is not null
                ? $"Route: {res.Route.Destination}/{res.Route.Prefix} via {res.Route.Gateway ?? "Direct"} on {res.Route.InterfaceName} (Metric {res.Route.Metric})"
                : "Route: No route found.";

            if (res.BlockedByBlockList) FirewallResultText.Text = "Firewall: BLOCKED by Global Block List";
            else if (res.BlockedByKillSwitch) FirewallResultText.Text = "Firewall: BLOCKED by Kill Switch";
            else FirewallResultText.Text = "Firewall: Allowed";

            TcpResultText.Text = res.TcpLatencyMs.HasValue
                ? $"TCP Probe (:{port}): Connected in {res.TcpLatencyMs} ms"
                : $"TCP Probe (:{port}): Failed ({res.TcpError ?? "N/A"})";

            TraceOutputBox.Text = res.TracerouteHops.Count > 0
                ? string.Join("\n", res.TracerouteHops)
                : "No traceroute hops recorded.";
        }
        finally
        {
            CheckBtn.IsEnabled = true;
        }
    }
}
