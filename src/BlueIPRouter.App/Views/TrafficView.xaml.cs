using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BlueIPRouter.App.ViewModels;

namespace BlueIPRouter.App.Views;

public partial class TrafficView : UserControl
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;

    public TrafficView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await _vm.RefreshAsync();
        Loaded += (_, _) => { if (LivePollSwitch.IsChecked == true) _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    private void LivePoll_Click(object sender, RoutedEventArgs e)
    {
        if (LivePollSwitch.IsChecked == true) _timer.Start();
        else _timer.Stop();
    }
}
