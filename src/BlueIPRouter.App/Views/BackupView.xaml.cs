using System.IO;
using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.Services;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;
using Microsoft.Win32;

namespace BlueIPRouter.App.Views;

public partial class BackupView : UserControl
{
    private readonly MainViewModel _vm;

    public BackupView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "JSON Files (*.json)|*.json",
            FileName = $"BlueIPRouter-backup-{DateTime.Now:yyyyMMdd}.json"
        };
        if (dlg.ShowDialog() != true) return;

        var bundle = new BackupBundle
        {
            Rules = _vm.DraftRules.ToList(),
            KillSwitch = _vm.DraftKillSwitch,
            BlockList = _vm.DraftBlockList.ToList(),
            Profiles = _vm.Profiles.ToList(),
            Automation = _vm.DraftAutomation
        };
        BirJson.Save(dlg.FileName, bundle);
        _vm.BannerMessage = $"Exported configuration to {Path.GetFileName(dlg.FileName)}.";
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "JSON Files (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;

        var bundle = BirJson.Load<BackupBundle>(dlg.FileName);
        if (bundle is null)
        {
            _vm.BannerMessage = "Invalid backup JSON file.";
            return;
        }

        _vm.DraftRules.Clear();
        foreach (var r in bundle.Rules) _vm.DraftRules.Add(r);
        _vm.DraftKillSwitch = bundle.KillSwitch;
        _vm.DraftBlockList.Clear();
        foreach (var b in bundle.BlockList) _vm.DraftBlockList.Add(b);
        _vm.Profiles.Clear();
        foreach (var p in bundle.Profiles) _vm.Profiles.Add(p);
        _vm.DraftAutomation = bundle.Automation;
        _vm.SaveDrafts();
        _vm.BannerMessage = "Backup imported. Click Apply to enforce.";
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.ServiceRunning)
            await ServiceClient.SendAsync(new IpcRequest { Command = IpcCommandType.RemoveAll });

        if (UninstallCheck.IsChecked == true)
            await Task.Run(ServiceClient.UninstallService);

        _vm.DraftRules.Clear();
        _vm.DraftBlockList.Clear();
        _vm.Profiles.Clear();
        _vm.DraftKillSwitch = new KillSwitchConfig();
        _vm.DraftAutomation = new AutomationConfig();
        _vm.SaveDrafts();
        _vm.BannerMessage = "Configuration reset to default.";
        await _vm.RefreshAsync();
    }
}
