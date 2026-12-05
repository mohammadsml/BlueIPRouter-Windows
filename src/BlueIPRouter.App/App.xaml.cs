using System.Windows;
using BlueIPRouter.App.Services;

namespace BlueIPRouter.App;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--install-service"))
        {
            int code = ServiceClient.ExecuteElevatedInstall();
            Shutdown(code);
            return;
        }
        if (e.Args.Contains("--uninstall-service"))
        {
            int code = ServiceClient.ExecuteElevatedUninstall();
            Shutdown(code);
            return;
        }

        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;

        int idx = Array.IndexOf(e.Args, "--screenshot");
        if (idx >= 0 && idx + 1 < e.Args.Length)
        {
            var outDir = e.Args[idx + 1];
            window.SkipAutoRefresh = true;
            window.Loaded += async (_, _) =>
            {
                try { await window.CaptureScreenshotsAsync(outDir); }
                finally
                {
                    window.ForceExit();
                    Environment.Exit(0);
                }
            };
        }

        window.Show();
    }
}
