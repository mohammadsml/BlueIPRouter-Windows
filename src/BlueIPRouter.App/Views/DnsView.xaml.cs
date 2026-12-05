using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.Services;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class DnsView : UserControl
{
    private readonly MainViewModel _vm;

    public DnsView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private async void FlushDns_Click(object sender, RoutedEventArgs e)
    {
        var resp = await ServiceClient.SendAsync(new IpcRequest { Command = IpcCommandType.FlushDns });
        _vm.BannerMessage = resp.Ok ? "Windows DNS cache flushed." : (resp.Error ?? "Failed to flush DNS.");
    }

    private async void AddNrpt_Click(object sender, RoutedEventArgs e)
    {
        var domain = DomainBox.Text.Trim();
        var dns = DnsBox.Text.Trim();
        if (string.IsNullOrEmpty(domain) || string.IsNullOrEmpty(dns)) return;

        var resp = await ServiceClient.SendAsync(new IpcRequest
        {
            Command = IpcCommandType.AddNrptRule,
            Domain = domain,
            DnsServers = dns
        });
        _vm.BannerMessage = resp.Ok ? $"Added NRPT rule for {domain}." : (resp.Error ?? "Failed to add NRPT rule.");
        DomainBox.Clear();
        DnsBox.Clear();
        await _vm.RefreshAsync();
    }

    private async void RemoveNrpt_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NrptRuleInfo rule })
        {
            var resp = await ServiceClient.SendAsync(new IpcRequest
            {
                Command = IpcCommandType.RemoveNrptRule,
                Domain = rule.Name
            });
            _vm.BannerMessage = resp.Ok ? "Removed NRPT rule." : resp.Error;
            await _vm.RefreshAsync();
        }
    }
}
