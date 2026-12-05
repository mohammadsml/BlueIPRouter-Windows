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
        window.Show();
    }
}
