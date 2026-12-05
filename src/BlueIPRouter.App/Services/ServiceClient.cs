using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using BlueIPRouter.Core.Models;
using Microsoft.Win32;

namespace BlueIPRouter.App.Services;

public sealed record PublicIpInfo(string Ip, string? Country, string? City, string? Org);

public static class ServiceClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static (bool Installed, bool Running, string Label) GetServiceState()
    {
        try
        {
            using var sc = new ServiceController(BirPaths.ServiceName);
            var status = sc.Status;
            bool running = status == ServiceControllerStatus.Running;
            return (true, running, running ? "Persistence on" : "Persistence off");
        }
        catch
        {
            return (false, false, "Service not installed");
        }
    }

    public static async Task<IpcResponse> SendAsync(IpcRequest request, CancellationToken ct = default)
    {
        try
        {
            await using var client = new NamedPipeClientStream(".", BirPaths.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(2500, ct);

            await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);

            await writer.WriteLineAsync(JsonSerializer.Serialize(request, BirJson.Options));
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line))
                return new IpcResponse { Ok = false, Error = "Empty response from service." };

            return JsonSerializer.Deserialize<IpcResponse>(line, BirJson.Options)
                   ?? new IpcResponse { Ok = false, Error = "Invalid JSON response." };
        }
        catch (System.TimeoutException)
        {
            return new IpcResponse { Ok = false, Error = "Service is not running or did not respond." };
        }
        catch (Exception ex)
        {
            return new IpcResponse { Ok = false, Error = ex.Message };
        }
    }

    public static string? FindBundledServiceExe()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidate1 = Path.Combine(baseDir, "service", "BlueIPRouter.Service.exe");
        if (File.Exists(candidate1)) return candidate1;
        var candidate2 = Path.Combine(baseDir, "BlueIPRouter.Service.exe");
        if (File.Exists(candidate2)) return candidate2;
        return null;
    }

    public static (bool Ok, string Message) InstallAndStartService()
    {
        var exe = FindBundledServiceExe();
        if (exe is null)
            return (false, $"BlueIPRouter.Service.exe not found next to {AppContext.BaseDirectory}");

        var selfExe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(selfExe))
            return (false, "Could not determine application executable path.");

        return RunElevatedSelf("--install-service");
    }

    public static (bool Ok, string Message) UninstallService()
    {
        return RunElevatedSelf("--uninstall-service");
    }

    private static (bool Ok, string Message) RunElevatedSelf(string arg)
    {
        try
        {
            var selfExe = Environment.ProcessPath!;
            var psi = new ProcessStartInfo
            {
                FileName = selfExe,
                Arguments = arg,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            if (proc is null) return (false, "Failed to launch elevated installer.");
            proc.WaitForExit(20000);
            if (proc.ExitCode == 0) return (true, "Success");

            var logPath = Path.Combine(BirPaths.UserDir, "service-install.log");
            var details = File.Exists(logPath) ? File.ReadAllText(logPath).Trim() : $"Exit code {proc.ExitCode}";
            return (false, details);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static int ExecuteElevatedInstall()
    {
        var logPath = Path.Combine(BirPaths.UserDir, "service-install.log");
        Directory.CreateDirectory(BirPaths.UserDir);
        try
        {
            var exe = FindBundledServiceExe();
            if (exe is null)
            {
                File.WriteAllText(logPath, "BlueIPRouter.Service.exe not found.");
                return 2;
            }

            bool exists = false;
            try
            {
                using var scCheck = new ServiceController(BirPaths.ServiceName);
                _ = scCheck.Status;
                exists = true;
            }
            catch { }

            string quotedBin = $"\"{exe}\"";
            var (cfgOk, cfgOut) = exists
                ? RunSc(["config", BirPaths.ServiceName, "binPath=", quotedBin, "start=", "auto"])
                : RunSc(["create", BirPaths.ServiceName, "binPath=", quotedBin, "start=", "auto", "DisplayName=", BirPaths.ServiceDisplayName]);

            if (!cfgOk)
            {
                File.WriteAllText(logPath, $"Service configure failed: {cfgOut}");
                return 3;
            }

            // Ensure failure recovery restarts service automatically
            RunSc(["failure", BirPaths.ServiceName, "reset=", "60", "actions=", "restart/5000/restart/5000/restart/10000"]);

            using var sc = new ServiceController(BirPaths.ServiceName);
            if (sc.Status != ServiceControllerStatus.Running)
            {
                if (sc.Status == ServiceControllerStatus.Stopped)
                    sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
            }

            File.WriteAllText(logPath, "Service installed and started successfully.");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(logPath, ex.ToString());
            return 1;
        }
    }

    public static int ExecuteElevatedUninstall()
    {
        var logPath = Path.Combine(BirPaths.UserDir, "service-install.log");
        Directory.CreateDirectory(BirPaths.UserDir);
        try
        {
            try
            {
                using var sc = new ServiceController(BirPaths.ServiceName);
                if (sc.Status != ServiceControllerStatus.Stopped)
                {
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                }
            }
            catch { }

            var (ok, outMsg) = RunSc(["delete", BirPaths.ServiceName]);
            File.WriteAllText(logPath, outMsg);
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            File.WriteAllText(logPath, ex.Message);
            return 1;
        }
    }

    private static (bool Ok, string Output) RunSc(IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "sc.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEnd();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return (p.ExitCode == 0, $"{stdout} {stderr}".Trim());
    }

    public static bool GetOpenAtLogin()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue("BlueIPRouter") is string;
    }

    public static void SetOpenAtLogin(bool enable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key is null) return;
        if (enable && Environment.ProcessPath is { } exe)
            key.SetValue("BlueIPRouter", $"\"{exe}\"");
        else
            key.DeleteValue("BlueIPRouter", throwOnMissingValue: false);
    }

    public static async Task<PublicIpInfo?> FetchPublicIpAsync()
    {
        try
        {
            var ip = (await Http.GetStringAsync("https://api.ipify.org")).Trim();
            if (string.IsNullOrWhiteSpace(ip)) return null;
            try
            {
                var json = await Http.GetStringAsync($"https://ipinfo.io/{ip}/json");
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                return new PublicIpInfo(
                    ip,
                    root.TryGetProperty("country", out var c) ? c.GetString() : null,
                    root.TryGetProperty("city", out var ct) ? ct.GetString() : null,
                    root.TryGetProperty("org", out var o) ? o.GetString() : null);
            }
            catch
            {
                return new PublicIpInfo(ip, null, null, null);
            }
        }
        catch
        {
            return null;
        }
    }

    public static async Task<string?> CheckLatestReleaseVersionAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/mohammadsml/BlueIPRouter-Windows/releases/latest");
            req.Headers.UserAgent.ParseAdd("BlueIPRouter-Windows");
            var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("tag_name", out var tag) ? tag.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
