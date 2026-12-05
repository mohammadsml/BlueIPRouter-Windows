using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.App.Views;
using Forms = System.Windows.Forms;

namespace BlueIPRouter.App;

public partial class MainWindow
{
    public MainViewModel ViewModel { get; } = new();
    private Forms.NotifyIcon? _trayIcon;
    private bool _allowClose;

    public bool SkipAutoRefresh { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = ViewModel;
        InitTrayIcon();
        NavigateTo("Dashboard");
        Loaded += async (_, _) =>
        {
            if (!SkipAutoRefresh) await ViewModel.RefreshAsync();
        };
    }

    private void InitTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Text = "BlueIPRouter",
            Icon = System.Drawing.SystemIcons.Shield,
            Visible = true
        };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open BlueIPRouter", null, (_, _) => RestoreWindow());
        menu.Items.Add("Refresh", null, async (_, _) => await ViewModel.RefreshAsync());
        menu.Items.Add("Apply Changes", null, async (_, _) => await ViewModel.ApplyAsync());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _allowClose = true;
            _trayIcon.Visible = false;
            System.Windows.Application.Current.Shutdown();
        });
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => RestoreWindow();
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _trayIcon?.Dispose();
        base.OnClosing(e);
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string page })
        {
            NavigateTo(page);
        }
    }

    private void NavigateTo(string page)
    {
        ViewModel.SelectedPage = page;
        PageHost.Content = page switch
        {
            "Dashboard" => new DashboardView(ViewModel),
            "Connections" => new ConnectionsView(ViewModel),
            "Traffic" => new TrafficView(ViewModel),
            "SpeedTest" => new SpeedTestView(ViewModel),
            "Rules" => new RulesView(ViewModel),
            "Profiles" => new ProfilesView(ViewModel),
            "KillSwitch" => new KillSwitchView(ViewModel),
            "BlockList" => new BlockListView(ViewModel),
            "RoutingTable" => new RoutingTableView(ViewModel),
            "PathCheck" => new PathCheckView(ViewModel),
            "DNS" => new DnsView(ViewModel),
            "Adapters" => new AdaptersView(ViewModel),
            "Automation" => new AutomationView(ViewModel),
            "Service" => new ServiceView(ViewModel),
            "Backup" => new BackupView(ViewModel),
            "Activity" => new ActivityView(ViewModel),
            "About" => new AboutView(),
            _ => new DashboardView(ViewModel)
        };
    }

    public async Task CaptureScreenshotsAsync(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        await ViewModel.RefreshAsync();
        await Task.Delay(500);

        foreach (var page in new[] { "Dashboard", "Rules", "KillSwitch", "RoutingTable" })
        {
            NavigateTo(page);
            int w = ActualWidth > 0 ? (int)ActualWidth : 1120;
            int h = ActualHeight > 0 ? (int)ActualHeight : 740;
            Measure(new System.Windows.Size(w, h));
            Arrange(new Rect(0, 0, w, h));
            UpdateLayout();
            await Task.Delay(300);

            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(this);

            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            await using var fs = File.Create(Path.Combine(outputDir, $"{page.ToLowerInvariant()}.png"));
            encoder.Save(fs);
        }
    }

    public void ForceExit()
    {
        _allowClose = true;
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        Close();
    }
}
