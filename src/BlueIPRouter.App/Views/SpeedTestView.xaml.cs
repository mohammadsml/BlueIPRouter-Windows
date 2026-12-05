using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Routing;

namespace BlueIPRouter.App.Views;

public partial class SpeedTestView : UserControl
{
    private readonly MainViewModel _vm;
    private CancellationTokenSource? _cts;

    public SpeedTestView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        var items = new List<string> { "System Default" };
        items.AddRange(vm.Interfaces.Where(i => i.IsUp && !i.IsLoopback && i.PrimaryIpv4 is not null).Select(i => i.Name));
        InterfaceCombo.ItemsSource = items;
        InterfaceCombo.SelectedIndex = 0;
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            return;
        }

        _cts = new CancellationTokenSource();
        RunBtn.Content = "Cancel";
        var selectedName = InterfaceCombo.SelectedItem?.ToString() ?? "System Default";
        var bindIp = selectedName == "System Default"
            ? null
            : _vm.Interfaces.FirstOrDefault(i => i.Name == selectedName)?.PrimaryIpv4;

        try
        {
            var progress = new Progress<string>(msg => StatusText.Text = msg);
            var res = await SpeedTestEngine.RunCloudflareAsync(selectedName, bindIp, progress, _cts.Token);

            DlText.Text = $"{res.DownloadMbps} Mbps";
            UlText.Text = $"{res.UploadMbps} Mbps";
            PingText.Text = $"{res.IdlePingMs} ms / {res.JitterMs} ms";
            LoadedPingText.Text = $"{res.LoadedPingMs} ms";
            EgressText.Text = $"Egress IP: {res.PublicIp ?? "Unknown"}";
            StatusText.Text = "Speed test complete.";
            _vm.AddSpeedTestResult(res);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Speed test cancelled.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            RunBtn.Content = "Start Speed Test";
        }
    }
}
