using System.Windows;
using System.Windows.Controls;
using BlueIPRouter.App.ViewModels;
using BlueIPRouter.Core.Models;

namespace BlueIPRouter.App.Views;

public partial class ProfilesView : UserControl
{
    private readonly MainViewModel _vm;

    public ProfilesView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileNameBox.Text.Trim();
        if (string.IsNullOrEmpty(name)) return;

        var gw = GatewayBox.Text.Trim();
        _vm.Profiles.Add(new NetworkProfile
        {
            Name = name,
            AutoSwitchGateway = string.IsNullOrEmpty(gw) ? null : gw,
            ActiveRuleIds = _vm.DraftRules.Where(r => r.Enabled).Select(r => r.Id).ToList(),
            KillSwitchEnabledOverride = _vm.DraftKillSwitch.Enabled
        });
        _vm.SaveDrafts();
        ProfileNameBox.Clear();
        GatewayBox.Clear();
    }

    private void Activate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NetworkProfile profile })
        {
            var activeSet = profile.ActiveRuleIds.ToHashSet();
            foreach (var r in _vm.DraftRules)
                r.Enabled = activeSet.Contains(r.Id);

            if (profile.KillSwitchEnabledOverride.HasValue)
                _vm.DraftKillSwitch.Enabled = profile.KillSwitchEnabledOverride.Value;

            foreach (var p in _vm.Profiles) p.IsActive = p.Id == profile.Id;
            _vm.SaveDrafts();
            _vm.BannerMessage = $"Activated profile “{profile.Name}”. Click Apply to update system routes.";
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NetworkProfile profile })
        {
            _vm.Profiles.Remove(profile);
            _vm.SaveDrafts();
        }
    }
}
