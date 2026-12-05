using System.Diagnostics;
using System.Runtime.InteropServices;
using BlueIPRouter.Core.Models;
using Microsoft.Win32;

namespace BlueIPRouter.Core.Windows;

public static class Win32DnsAndAdapters
{
    private const string NrptRegPath = @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig";

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern uint DnsFlushResolverCacheNative();

    public static bool FlushDnsCache()
    {
        try
        {
            return DnsFlushResolverCacheNative() == 1;
        }
        catch
        {
            return RunTool("ipconfig.exe", ["/flushdns"]).Ok;
        }
    }

    public static (bool Ok, string Output) SetAdapterState(string interfaceName, bool enable)
    {
        return RunTool("netsh.exe", ["interface", "set", "interface", $"name={interfaceName}", enable ? "admin=enabled" : "admin=disabled"]);
    }

    public static (bool Ok, string Output) RenewDhcp(string interfaceName)
    {
        return RunTool("ipconfig.exe", ["/renew", interfaceName]);
    }

    public static (bool Ok, string Output) SetAdapterMtu(string interfaceName, int mtu)
    {
        return RunTool("netsh.exe", ["interface", "ipv4", "set", "subinterface", interfaceName, $"mtu={mtu}", "store=persistent"]);
    }

    public static List<NrptRuleInfo> GetNrptRules()
    {
        var list = new List<NrptRuleInfo>();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(NrptRegPath);
            if (key is null) return list;
            foreach (var subName in key.GetSubKeyNames())
            {
                using var sub = key.OpenSubKey(subName);
                if (sub is null) continue;
                var ns = sub.GetValue("Name") as string[] ?? [];
                var dns = sub.GetValue("GenericDNSServers") as string ?? string.Empty;
                list.Add(new NrptRuleInfo
                {
                    Name = subName,
                    Namespace = string.Join(", ", ns),
                    NameServers = dns
                });
            }
        }
        catch { }
        return list;
    }

    public static (bool Ok, string Output) AddNrptRule(string domain, string dnsServers)
    {
        var ns = domain.StartsWith('.') ? domain : "." + domain;
        var cleanDns = string.Join(",", dnsServers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var script = $"Add-DnsClientNrptRule -Namespace '{ns}' -NameServers {cleanDns}";
        return RunTool("powershell.exe", ["-NoProfile", "-Command", script]);
    }

    public static (bool Ok, string Output) RemoveNrptRule(string ruleName)
    {
        var safe = ruleName.Replace("'", "''");
        var script = $"Remove-DnsClientNrptRule -Name '{safe}' -Force";
        return RunTool("powershell.exe", ["-NoProfile", "-Command", script]);
    }

    private static (bool Ok, string Output) RunTool(string exe, IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return (false, "Failed to start process.");
            var stdout = p.StandardOutput.ReadToEnd();
            var stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            var combined = string.IsNullOrWhiteSpace(stderr) ? stdout : $"{stdout}\n{stderr}";
            return (p.ExitCode == 0, combined.Trim());
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
