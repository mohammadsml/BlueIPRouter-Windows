using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.Services;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class ActivityView : UserControl
{
    private readonly MainViewModel _vm;

    public ActivityView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        await ServiceClient.SendAsync(new IpcRequest { Command = IpcCommandType.ClearEvents });
        _vm.Events.Clear();
    }
}
