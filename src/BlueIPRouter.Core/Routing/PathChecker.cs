using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using BlueIPRouter.Core.Models;
using BlueIPRouter.Core.Windows;

namespace BlueIPRouter.Core.Routing;

public sealed class PathCheckResult
{
    public string Query { get; set; } = string.Empty;
    public List<string> ResolvedIps { get; set; } = [];
    public string? PrimaryIp { get; set; }
    public RouteLookup? Route { get; set; }
    public bool BlockedByKillSwitch { get; set; }
    public bool BlockedByBlockList { get; set; }
    public double? TcpLatencyMs { get; set; }
    public string? TcpError { get; set; }
    public List<string> TracerouteHops { get; set; } = [];
}

public static class PathChecker
{
    public static async Task<PathCheckResult> CheckAsync(
        string query,
        List<InterfaceSnapshot> interfaces,
        HelperStatus? status,
        int tcpPort = 443,
        CancellationToken ct = default)
    {
        var result = new PathCheckResult { Query = query.Trim() };
        if (string.IsNullOrWhiteSpace(result.Query)) return result;

        if (IPAddress.TryParse(result.Query, out var parsedIp) && parsedIp.AddressFamily == AddressFamily.InterNetwork)
        {
            result.ResolvedIps = [parsedIp.ToString()];
        }
        else
        {
            result.ResolvedIps = RoutePlanner.ResolveIPv4(result.Query);
        }

        result.PrimaryIp = result.ResolvedIps.FirstOrDefault();
        if (result.PrimaryIp is null) return result;

        result.Route = Win32Routing.LookupBestRoute(result.PrimaryIp, interfaces);

        if (status is not null)
        {
            result.BlockedByBlockList = status.BlockList.Active &&
                                        status.BlockList.Denied.Any(c => Utils.IpUtils.CidrContains(c, result.PrimaryIp));
            if (status.KillSwitch.Active && result.Route?.InterfaceName is { } ifName &&
                status.KillSwitch.Interfaces.Contains(ifName, StringComparer.OrdinalIgnoreCase))
            {
                result.BlockedByKillSwitch = status.KillSwitch.Mode == KillSwitchMode.Destinations
                    ? status.KillSwitch.Blocked.Any(c => Utils.IpUtils.CidrContains(c, result.PrimaryIp))
                    : !status.KillSwitch.Allowed.Any(c => Utils.IpUtils.CidrContains(c, result.PrimaryIp));
            }
        }

        // TCP connect probe
        try
        {
            using var tcp = new TcpClient();
            var sw = Stopwatch.StartNew();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(4000);
            await tcp.ConnectAsync(result.PrimaryIp, tcpPort, cts.Token);
            sw.Stop();
            result.TcpLatencyMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
        }
        catch (Exception ex)
        {
            result.TcpError = ex.Message;
        }

        // Lightweight ICMP Traceroute (max 15 hops)
        result.TracerouteHops = await TracerouteAsync(result.PrimaryIp, 15, ct);
        return result;
    }

    private static async Task<List<string>> TracerouteAsync(string targetIp, int maxHops, CancellationToken ct)
    {
        var hops = new List<string>();
        using var ping = new Ping();
        var buffer = new byte[32];

        for (int ttl = 1; ttl <= maxHops; ttl++)
        {
            if (ct.IsCancellationRequested) break;
            var opts = new PingOptions(ttl, dontFragment: true);
            var sw = Stopwatch.StartNew();
            try
            {
                var reply = await ping.SendPingAsync(targetIp, 1200, buffer, opts);
                sw.Stop();
                if (reply.Status is IPStatus.Success or IPStatus.TtlExpired)
                {
                    hops.Add($"{ttl,2}.  {reply.Address}  ({sw.ElapsedMilliseconds} ms)");
                    if (reply.Status == IPStatus.Success) break;
                }
                else
                {
                    hops.Add($"{ttl,2}.  *  ({reply.Status})");
                }
            }
            catch
            {
                hops.Add($"{ttl,2}.  *");
            }
        }
        return hops;
    }
}
