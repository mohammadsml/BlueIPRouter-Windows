using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.Core.Routing;

public static class SpeedTestEngine
{
    public static async Task<SpeedTestResult> RunCloudflareAsync(
        string interfaceName,
        string? bindLocalIpv4,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var handler = new SocketsHttpHandler();
        if (!string.IsNullOrWhiteSpace(bindLocalIpv4) && IPAddress.TryParse(bindLocalIpv4, out var localIp))
        {
            handler.ConnectCallback = async (ctx, token) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                socket.Bind(new IPEndPoint(localIp, 0));
                await socket.ConnectAsync(ctx.DnsEndPoint, token);
                return new NetworkStream(socket, ownsSocket: true);
            };
        }

        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BlueIPRouter-Windows/2.0");

        progress?.Report("Checking egress IP...");
        string? publicIp = null;
        try
        {
            publicIp = (await http.GetStringAsync("https://api.ipify.org", ct)).Trim();
        }
        catch { }

        progress?.Report("Measuring idle ping & jitter...");
        var (idlePing, jitter) = await MeasurePingAsync(http, 6, ct);

        progress?.Report("Testing download speed (25 MB)...");
        var loadedPings = new List<double>();
        using var dlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pingTask = Task.Run(async () =>
        {
            while (!dlCts.IsCancellationRequested)
            {
                var (p, _) = await MeasurePingAsync(http, 1, dlCts.Token);
                if (p > 0) loadedPings.Add(p);
                await Task.Delay(350, dlCts.Token).ConfigureAwait(false);
            }
        }, dlCts.Token);

        var dlSw = Stopwatch.StartNew();
        long dlBytes = 0;
        using (var resp = await http.GetAsync("https://speed.cloudflare.com/__down?bytes=25000000", HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            var buf = new byte[65536];
            int read;
            while ((read = await stream.ReadAsync(buf, ct)) > 0)
                dlBytes += read;
        }
        dlSw.Stop();
        dlCts.Cancel();
        try { await pingTask; } catch { }

        double dlMbps = (dlBytes * 8.0) / (dlSw.Elapsed.TotalSeconds * 1_000_000.0);

        progress?.Report("Testing upload speed (10 MB)...");
        var payload = new byte[10_000_000];
        Random.Shared.NextBytes(payload);
        var ulSw = Stopwatch.StartNew();
        using (var content = new ByteArrayContent(payload))
        {
            var ulResp = await http.PostAsync("https://speed.cloudflare.com/__up", content, ct);
            ulResp.EnsureSuccessStatusCode();
        }
        ulSw.Stop();
        double ulMbps = (payload.Length * 8.0) / (ulSw.Elapsed.TotalSeconds * 1_000_000.0);

        double loadedPing = loadedPings.Count > 0 ? loadedPings.Average() : idlePing;

        return new SpeedTestResult
        {
            Timestamp = DateTime.UtcNow,
            InterfaceName = interfaceName,
            PublicIp = publicIp,
            DownloadMbps = Math.Round(dlMbps, 2),
            UploadMbps = Math.Round(ulMbps, 2),
            IdlePingMs = Math.Round(idlePing, 1),
            JitterMs = Math.Round(jitter, 1),
            LoadedPingMs = Math.Round(loadedPing, 1)
        };
    }

    private static async Task<(double AvgMs, double JitterMs)> MeasurePingAsync(HttpClient http, int count, CancellationToken ct)
    {
        var samples = new List<double>();
        for (int i = 0; i < count; i++)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                using var r = await http.GetAsync("https://speed.cloudflare.com/__down?bytes=0", ct);
                sw.Stop();
                samples.Add(sw.Elapsed.TotalMilliseconds);
            }
            catch { }
        }
        if (samples.Count == 0) return (0, 0);
        double avg = samples.Average();
        double jitter = samples.Count > 1
            ? samples.Zip(samples.Skip(1), (a, b) => Math.Abs(a - b)).Average()
            : 0;
        return (avg, jitter);
    }
}
