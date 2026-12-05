using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using System.Runtime.InteropServices;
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
    private static string InstallLogPath => Path.Combine(Path.GetTempPath(), "blueiprouter-service-install.log");

    public static (bool Installed, bool Running, string Label) GetServiceState()
    {
        try
        {
            using var sc = new ServiceController(BirPaths.ServiceName);
            var status = sc.Status;
            bool running = status == ServiceControllerStatus.Running;
            return (true, running, running ? "Persistence on" : $"Persistence off ({status})");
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

            await writer.WriteLineAsync(JsonSerializer.Serialize(request, BirJson.CompactOptions));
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
            return (false, $"BlueIPRouter.Service.exe not found in {AppContext.BaseDirectory}");

        if (string.IsNullOrEmpty(Environment.ProcessPath))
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
            if (File.Exists(InstallLogPath)) File.Delete(InstallLogPath);
            var psi = new ProcessStartInfo
            {
                FileName = Environment.ProcessPath!,
                Arguments = arg,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            if (proc is null) return (false, "Failed to launch elevated installer.");
            proc.WaitForExit(20000);
            if (proc.ExitCode == 0) return (true, "Success");

            var details = File.Exists(InstallLogPath) ? File.ReadAllText(InstallLogPath).Trim() : $"Exit code {proc.ExitCode}";
            return (false, details);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static int ExecuteElevatedInstall()
    {
        try
        {
            var exe = FindBundledServiceExe();
            if (exe is null)
            {
                File.WriteAllText(InstallLogPath, $"BlueIPRouter.Service.exe not found in {AppContext.BaseDirectory}");
                return 2;
            }

            string binaryPath = $"\"{exe}\"";
            IntPtr scm = OpenSCManagerW(null, null, 0xF003F /* SC_MANAGER_ALL_ACCESS */);
            if (scm == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                File.WriteAllText(InstallLogPath, $"OpenSCManagerW failed with Win32 error {err}");
                return 3;
            }

            try
            {
                IntPtr svc = OpenServiceW(scm, BirPaths.ServiceName, 0xF01FF /* SERVICE_ALL_ACCESS */);
                if (svc == IntPtr.Zero)
                {
                    svc = CreateServiceW(
                        scm,
                        BirPaths.ServiceName,
                        BirPaths.ServiceDisplayName,
                        0xF01FF,
                        0x00000010, // SERVICE_WIN32_OWN_PROCESS
                        0x00000002, // SERVICE_AUTO_START
                        0x00000001, // SERVICE_ERROR_NORMAL
                        binaryPath,
                        null, IntPtr.Zero, null, null, null);

                    if (svc == IntPtr.Zero)
                    {
                        int err = Marshal.GetLastWin32Error();
                        File.WriteAllText(InstallLogPath, $"CreateServiceW failed with Win32 error {err}");
                        return 4;
                    }
                }
                else
                {
                    if (!ChangeServiceConfigW(svc, 0xFFFFFFFF, 0x00000002, 0xFFFFFFFF, binaryPath, null, IntPtr.Zero, null, null, null, BirPaths.ServiceDisplayName))
                    {
                        int err = Marshal.GetLastWin32Error();
                        File.WriteAllText(InstallLogPath, $"ChangeServiceConfigW failed with Win32 error {err}");
                        CloseServiceHandle(svc);
                        return 5;
                    }
                }

                try
                {
                    if (!StartServiceW(svc, 0, IntPtr.Zero))
                    {
                        int err = Marshal.GetLastWin32Error();
                        // 1056 = ERROR_SERVICE_ALREADY_RUNNING
                        if (err != 1056)
                        {
                            File.WriteAllText(InstallLogPath, $"StartServiceW failed with Win32 error {err}");
                            return 6;
                        }
                    }
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }

            using var sc = new ServiceController(BirPaths.ServiceName);
            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
            File.WriteAllText(InstallLogPath, "Service installed and started successfully.");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(InstallLogPath, ex.ToString());
            return 1;
        }
    }

    public static int ExecuteElevatedUninstall()
    {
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

            IntPtr scm = OpenSCManagerW(null, null, 0xF003F);
            if (scm == IntPtr.Zero) return 1;
            try
            {
                IntPtr svc = OpenServiceW(scm, BirPaths.ServiceName, 0xF01FF);
                if (svc == IntPtr.Zero) return 0;
                try
                {
                    bool ok = DeleteService(svc);
                    return ok ? 0 : 1;
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(InstallLogPath, ex.Message);
            return 1;
        }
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

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint dwAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateServiceW(
        IntPtr hSCManager, string lpServiceName, string lpDisplayName,
        uint dwDesiredAccess, uint dwServiceType, uint dwStartType, uint dwErrorControl,
        string lpBinaryPathName, string? lpLoadOrderGroup, IntPtr lpdwTagId,
        string? lpDependencies, string? lpServiceStartName, string? lpPassword);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChangeServiceConfigW(
        IntPtr hService, uint dwServiceType, uint dwStartType, uint dwErrorControl,
        string lpBinaryPathName, string? lpLoadOrderGroup, IntPtr lpdwTagId,
        string? lpDependencies, string? lpServiceStartName, string? lpPassword, string lpDisplayName);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartServiceW(IntPtr hService, uint dwNumServiceArgs, IntPtr lpServiceArgVectors);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(IntPtr hService);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);
}
