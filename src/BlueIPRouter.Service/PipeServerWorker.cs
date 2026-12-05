using System.IO.Pipes;
using System.Net.NetworkInformation;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.Service;

public sealed class PipeServerWorker(ReconcileEngine engine, ILogger<PipeServerWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("BlueIPRouter Service starting...");
        _ = Task.Run(() =>
        {
            try { engine.Apply(); }
            catch (Exception ex) { logger.LogError(ex, "Initial reconcile failed"); }
        }, stoppingToken);

        NetworkChange.NetworkAddressChanged += OnNetworkChanged;

        _ = Task.Run(() => PeriodicReconcileLoop(stoppingToken), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pipeSecurity = new PipeSecurity();
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow));
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow));

                await using var server = NamedPipeServerStreamAcl.Create(
                    BirPaths.PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 65536,
                    outBufferSize: 65536,
                    pipeSecurity);

                await server.WaitForConnectionAsync(stoppingToken);
                await HandleClientAsync(server, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Named pipe server error");
                await Task.Delay(500, stoppingToken);
            }
        }

        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        try
        {
            engine.Apply();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Reconcile on network change failed");
        }
    }

    private async Task PeriodicReconcileLoop(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(token))
        {
            try
            {
                engine.Apply();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Periodic reconcile failed");
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken token)
    {
        using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

        var line = await reader.ReadLineAsync(token);
        if (string.IsNullOrWhiteSpace(line)) return;

        IpcResponse response;
        try
        {
            var req = JsonSerializer.Deserialize<IpcRequest>(line, BirJson.Options)
                      ?? throw new InvalidOperationException("Invalid IPC request");

            switch (req.Command)
            {
                case IpcCommandType.GetStatus:
                    response = new IpcResponse { Ok = true, Status = engine.GetStatus() };
                    break;
                case IpcCommandType.Apply:
                    response = new IpcResponse { Ok = true, Status = engine.Apply(req.Rules, req.KillSwitch, req.BlockList, req.Automation) };
                    break;
                case IpcCommandType.RemoveAll:
                    response = new IpcResponse { Ok = true, Status = engine.RemoveAll() };
                    break;
                case IpcCommandType.KillSwitchOff:
                    response = new IpcResponse { Ok = true, Status = engine.KillSwitchOff() };
                    break;
                case IpcCommandType.DetectVpn:
                    response = new IpcResponse { Ok = true, Status = engine.Apply() };
                    break;
                case IpcCommandType.FlushDns:
                    bool flushed = BlueIPRouter.Core.Windows.Win32DnsAndAdapters.FlushDnsCache();
                    response = new IpcResponse { Ok = flushed, Message = flushed ? "DNS cache flushed." : "Failed to flush DNS cache." };
                    break;
                case IpcCommandType.SetAdapterState:
                {
                    var (ok, outMsg) = BlueIPRouter.Core.Windows.Win32DnsAndAdapters.SetAdapterState(req.InterfaceName ?? "", req.AdapterEnable ?? true);
                    response = new IpcResponse { Ok = ok, Message = outMsg, Error = ok ? null : outMsg };
                    break;
                }
                case IpcCommandType.RenewDhcp:
                {
                    var (ok, outMsg) = BlueIPRouter.Core.Windows.Win32DnsAndAdapters.RenewDhcp(req.InterfaceName ?? "");
                    response = new IpcResponse { Ok = ok, Message = outMsg, Error = ok ? null : outMsg };
                    break;
                }
                case IpcCommandType.SetMtu:
                {
                    var (ok, outMsg) = BlueIPRouter.Core.Windows.Win32DnsAndAdapters.SetAdapterMtu(req.InterfaceName ?? "", req.Mtu ?? 1500);
                    response = new IpcResponse { Ok = ok, Message = outMsg, Error = ok ? null : outMsg };
                    break;
                }
                case IpcCommandType.AddNrptRule:
                {
                    var (ok, outMsg) = BlueIPRouter.Core.Windows.Win32DnsAndAdapters.AddNrptRule(req.Domain ?? "", req.DnsServers ?? "");
                    response = new IpcResponse { Ok = ok, Message = outMsg, Error = ok ? null : outMsg };
                    break;
                }
                case IpcCommandType.RemoveNrptRule:
                {
                    var (ok, outMsg) = BlueIPRouter.Core.Windows.Win32DnsAndAdapters.RemoveNrptRule(req.Domain ?? "");
                    response = new IpcResponse { Ok = ok, Message = outMsg, Error = ok ? null : outMsg };
                    break;
                }
                case IpcCommandType.GetEvents:
                    response = new IpcResponse { Ok = true, Events = engine.GetEvents() };
                    break;
                case IpcCommandType.ClearEvents:
                    engine.ClearEvents();
                    response = new IpcResponse { Ok = true, Events = [] };
                    break;
                default:
                    throw new NotSupportedException($"Unknown command {req.Command}");
            }
        }
        catch (Exception ex)
        {
            response = new IpcResponse { Ok = false, Error = ex.Message };
        }

        await writer.WriteLineAsync(JsonSerializer.Serialize(response, BirJson.CompactOptions));
    }
}
