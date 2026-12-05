using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class AutomationView : UserControl
{
    private readonly MainViewModel _vm;

    public AutomationView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void Changed_Click(object sender, RoutedEventArgs e) => _vm.SaveDrafts();

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var triggerTag = (TriggerBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "VpnDisconnected";
        var actionTag = (ActionBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ArmKillSwitch";

        _vm.DraftAutomation.Rules.Add(new AutomationRule
        {
            Name = string.IsNullOrWhiteSpace(NameBox.Text) ? $"{triggerTag} -> {actionTag}" : NameBox.Text.Trim(),
            Enabled = true,
            Trigger = Enum.Parse<AutomationTriggerKind>(triggerTag),
            Action = Enum.Parse<AutomationActionKind>(actionTag),
            TargetInterface = string.IsNullOrWhiteSpace(IfaceBox.Text) ? null : IfaceBox.Text.Trim()
        });
        _vm.SaveDrafts();
        RulesList.Items.Refresh();
        NameBox.Clear();
        IfaceBox.Clear();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AutomationRule rule })
        {
            _vm.DraftAutomation.Rules.Remove(rule);
            _vm.SaveDrafts();
            RulesList.Items.Refresh();
        }
    }
}
