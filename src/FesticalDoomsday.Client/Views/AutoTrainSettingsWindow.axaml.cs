using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FesticalDoomsday.Client.Models;
using FesticalDoomsday.Client.Services;

namespace FesticalDoomsday.Client.Views;

public partial class AutoTrainSettingsWindow : Window
{
    private readonly CheckBox[] _enabled;
    private readonly ComboBox[] _tiers;
    private readonly TextBox[] _counts;

    public AutoTrainSettings? Result { get; private set; }

    public AutoTrainSettingsWindow() : this(string.Empty, new AutoTrainSettings())
    {
    }

    public AutoTrainSettingsWindow(string accountName, AutoTrainSettings settings)
    {
        InitializeComponent();
        AccountText.Text = accountName;
        _enabled = [Enabled1, Enabled2, Enabled3, Enabled4];
        _tiers = [Tier1, Tier2, Tier3, Tier4];
        _counts = [Count1, Count2, Count3, Count4];
        for (var i = 0; i < AutoTrainSettings.BarrackTypeCount; i++)
        {
            var plan = settings.Barracks[i];
            _enabled[i].IsChecked = plan.Enabled;
            _tiers[i].SelectedIndex = plan.TroopId == 0 ? 0 : plan.TroopId % 10 == 1 ? 1 : 2;
            _counts[i].Text = plan.BatchCount.ToString(CultureInfo.InvariantCulture);
        }
        FlowDirection = Localizer.Instance.IsRightToLeft
            ? Avalonia.Media.FlowDirection.RightToLeft
            : Avalonia.Media.FlowDirection.LeftToRight;
        WindowDrag.Attach(this);
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        var result = new AutoTrainSettings();
        for (var i = 0; i < AutoTrainSettings.BarrackTypeCount; i++)
        {
            if (!uint.TryParse(_counts[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ||
                count > 100000)
            {
                ValidationText.IsVisible = true;
                return;
            }
            result.Barracks[i].Enabled = _enabled[i].IsChecked == true;
            result.Barracks[i].BatchCount = count;
            result.Barracks[i].TroopId = _tiers[i].SelectedIndex switch
            {
                1 => new uint[] { 101, 111, 121, 131 }[i],
                2 => new uint[] { 102, 112, 122, 132 }[i],
                _ => 0
            };
        }
        Result = result;
        Close(result);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}