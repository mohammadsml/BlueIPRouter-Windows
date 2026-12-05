using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.Services;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class AdaptersView : UserControl
{
    private readonly MainViewModel _vm;

    public AdaptersView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private async void RenewDhcp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InterfaceSnapshot iface })
        {
            var resp = await ServiceClient.SendAsync(new IpcRequest
            {
                Command = IpcCommandType.RenewDhcp,
                InterfaceName = iface.Name
            });
            _vm.BannerMessage = resp.Ok ? $"DHCP renewed on {iface.Name}." : resp.Error;
            await _vm.RefreshAsync();
        }
    }

    private async void Disable_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InterfaceSnapshot iface })
        {
            var resp = await ServiceClient.SendAsync(new IpcRequest
            {
                Command = IpcCommandType.SetAdapterState,
                InterfaceName = iface.Name,
                AdapterEnable = false
            });
            _vm.BannerMessage = resp.Ok ? $"Disabled {iface.Name}." : resp.Error;
            await _vm.RefreshAsync();
        }
    }
}
