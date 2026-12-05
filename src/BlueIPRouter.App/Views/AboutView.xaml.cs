using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.Services;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        VersionText.Text = $"Version {BirPaths.AppVersion}";
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        UpdateStatusText.Text = "Checking GitHub Releases...";
        var latest = await ServiceClient.CheckLatestReleaseVersionAsync();
        UpdateStatusText.Text = latest is null
            ? "Could not check for updates."
            : $"Latest release on GitHub: {latest}";
    }
}
