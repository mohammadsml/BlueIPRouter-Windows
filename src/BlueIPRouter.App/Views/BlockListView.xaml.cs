using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;
using BlueIPRouter.Core.Utils;

namespace BlueIPRouter.App.Views;

public partial class BlockListView : UserControl
{
    private readonly MainViewModel _vm;

    public BlockListView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var val = EntryBox.Text.Trim();
        if (IpUtils.NormalizeCidr(val) is null && !IpUtils.IsValidDomain(val))
        {
            _vm.BannerMessage = $"“{val}” is not a valid IP, CIDR, or domain.";
            return;
        }
        _vm.BannerMessage = null;
        _vm.DraftBlockList.Add(new BlockEntry
        {
            Value = val,
            Enabled = true,
            Notes = NotesBox.Text.Trim()
        });
        _vm.SaveDrafts();
        EntryBox.Clear();
        NotesBox.Clear();
    }

    private void Toggle_Click(object sender, RoutedEventArgs e) => _vm.SaveDrafts();

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BlockEntry entry })
        {
            _vm.DraftBlockList.Remove(entry);
            _vm.SaveDrafts();
        }
    }
}
