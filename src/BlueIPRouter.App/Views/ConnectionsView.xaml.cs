using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class ConnectionsView : UserControl
{
    private readonly MainViewModel _vm;
    private readonly ICollectionView _view;

    public ConnectionsView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _view = CollectionViewSource.GetDefaultView(vm.Connections);
        _view.Filter = FilterPredicate;
    }

    private bool FilterPredicate(object obj)
    {
        if (obj is not LiveConnection c) return false;
        if (OutsideVpnCheck.IsChecked == true)
        {
            var iface = _vm.Interfaces.FirstOrDefault(i => i.Name == c.InterfaceName);
            if (iface is { IsVpn: true }) return false;
        }
        var q = FilterBox.Text.Trim();
        if (string.IsNullOrEmpty(q)) return true;
        return c.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               c.RemoteIp.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               (c.InterfaceName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => _view.Refresh();
    private void FilterChanged(object sender, RoutedEventArgs e) => _view.Refresh();

    private void BlockIp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LiveConnection conn })
        {
            if (_vm.DraftBlockList.All(b => b.Value != conn.RemoteIp))
            {
                _vm.DraftBlockList.Add(new BlockEntry
                {
                    Value = conn.RemoteIp,
                    Enabled = true,
                    Notes = $"Blocked from Connections ({conn.ProcessName})"
                });
                _vm.SaveDrafts();
                _vm.BannerMessage = $"Added {conn.RemoteIp} to Block List. Click Apply to enforce.";
            }
        }
    }
}
