using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using FesticalDoomsday.Client.Models;
using FesticalDoomsday.Client.Services;

namespace FesticalDoomsday.Client.Views;

public partial class FarmStatusWindow : Window
{
    public AccountSession? Account { get; }
    public event Action? SettingsRequested;
    public event Action<ulong>? MarchRecallRequested;
    public event Action? RecallAllRequested;
    public event Action? ResumePausedRequested;

    private readonly Dictionary<ulong, FarmRow> _rows = new();
    private readonly DispatcherTimer _etaTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _activeMarchCount;
    private ulong _pausedMarchCount;

    public FarmStatusWindow() : this(null)
    {
    }

    public FarmStatusWindow(AccountSession? account)
    {
        Account = account;
        InitializeComponent();
        AccountName.Text = account?.PlayerNameText ?? string.Empty;
        WindowDrag.Attach(this);
        _etaTimer.Tick += (_, _) => RefreshEtaRows();
        _etaTimer.Start();
        Localizer.Instance.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) =>
        {
            _etaTimer.Stop();
            Localizer.Instance.LanguageChanged -= OnLanguageChanged;
        };
    }

    public void ApplyFarmState(JsonElement message)
    {
        var pausedCount = message.TryGetProperty("paused_count", out var pausedValue)
            && pausedValue.ValueKind == JsonValueKind.Number
            && pausedValue.TryGetUInt64(out var pausedNumber)
            ? pausedNumber
            : 0UL;
        _pausedMarchCount = pausedCount;
        UpdatePausedButton(pausedCount);

        if (!message.TryGetProperty("marches", out var marches) || marches.ValueKind != JsonValueKind.Array)
            return;

        var seen = new HashSet<ulong>();
        var orderedRows = new List<FarmRow>();
        var count = 0;
        foreach (var march in marches.EnumerateArray())
        {
            count++;
            var marchIndex = GetUInt64(march, "march_index");
            if (marchIndex == 0)
                continue;

            var hero1 = GetUInt64(march, "hero1");
            var hero2 = GetUInt64(march, "hero2");
            var targetId = GetUInt64(march, "target_id");
            var targetType = GetUInt32(march, "target_type");
            var resourceType = GetUInt32(march, "resource_type");
            var resourceLevel = GetUInt32(march, "resource_level");
            var timeoutSeconds = GetUInt64(march, "timeout_seconds");
            var timeoutTotalSeconds = GetUInt64(march, "timeout_total_seconds");
            var timeoutEnd = timeoutSeconds > 0 && timeoutTotalSeconds > 0
                ? (DateTimeOffset?)DateTimeOffset.UtcNow.AddSeconds(timeoutSeconds)
                : null;
            var state = GetString(march, "state") ?? "marching";
            var hideEta = state is "returning" or "recalling";
            var progressState = new FarmProgressState(
                timeoutEnd is not null ? FarmProgressMode.Timeout : FarmProgressMode.Progress);

            if (!_rows.TryGetValue(marchIndex, out var row))
            {
                row = CreateFarmRow(marchIndex, hero1, hero2, progressState.Mode);
                _rows[marchIndex] = row;
            }
            else
            {
                UpdateHeroes(row, hero1, hero2);
            }
            seen.Add(marchIndex);
            orderedRows.Add(row);

            row.State = state;
            row.TargetType = targetType;
            row.ResourceType = resourceType;
            row.ResourceLevel = resourceLevel;
            row.TargetId = targetId;
            UpdateLocalizedRow(row);
            row.Progress.Foreground = Brush(progressState.ForegroundBrushKey);
            row.Start = hideEta ? null : ParseUtc(GetString(march, "start_utc"));
            row.End = hideEta ? null : ParseUtc(GetString(march, "end_utc"));
            row.TimeoutEnd = timeoutEnd;
            row.TimeoutTotalSeconds = timeoutTotalSeconds;
        }

        foreach (var stale in _rows.Values.Where(row => !seen.Contains(row.MarchIndex)).ToList())
        {
            _rows.Remove(stale.MarchIndex);
            MarchList.Children.Remove(stale.Root);
        }

        var desiredOrder = orderedRows.Select(row => row.Root).ToList();
        if (!MarchList.Children.SequenceEqual(desiredOrder))
        {
            MarchList.Children.Clear();
            foreach (var root in desiredOrder)
                MarchList.Children.Add(root);
        }

        _activeMarchCount = count;
        UpdateMarchCountText();
        RecallAllButton.IsEnabled = count > 0;
        RefreshEtaRows();
    }

    private void RefreshEtaRows()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var row in _rows.Values)
        {
            var label = row.Eta;
            var progress = row.Progress;
            var start = row.Start;
            var end = row.End;
            var timeoutEnd = row.TimeoutEnd;
            var timeoutTotal = row.TimeoutTotalSeconds;
            if (timeoutEnd is { } deadline && timeoutTotal > 0)
            {
                var timeoutRemainingSeconds = Math.Max(0, (deadline - now).TotalSeconds);
                progress.Value = Math.Clamp(timeoutRemainingSeconds / timeoutTotal * 100, 0, 100);
                label.Text = Localizer.Instance["FarmEtaUnavailable"];
                continue;
            }

            if (end is not { } endUtc)
            {
                label.Text = Localizer.Instance["FarmEtaUnavailable"];
                progress.Value = 0;
                continue;
            }

            var remaining = endUtc - now;
            if (remaining <= TimeSpan.Zero)
            {
                label.Text = Localizer.Instance["FarmEtaComplete"];
                progress.Value = 100;
                continue;
            }

            label.Text = Localizer.Instance.Format("FarmEta", FormatEta((ulong)Math.Ceiling(remaining.TotalSeconds)));
            if (start is { } startUtc && endUtc > startUtc)
            {
                var total = endUtc - startUtc;
                var elapsed = now - startUtc;
                var percent = elapsed <= TimeSpan.Zero ? 0
                    : elapsed >= total ? 100
                    : elapsed.TotalMilliseconds / total.TotalMilliseconds * 100;
                var elapsedPercent = Math.Clamp(percent, 0, 100);
                progress.Value = elapsedPercent;
                label.Text = Localizer.Instance.Format("FarmEtaElapsed", FormatEta((ulong)Math.Ceiling(remaining.TotalSeconds)), elapsedPercent.ToString("F0", System.Globalization.CultureInfo.CurrentCulture));
                ToolTip.SetTip(progress, Localizer.Instance.Format("FarmStarted", startUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")) + "\n" + Localizer.Instance.Format("FarmEnds", endUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")));
            }
            else
            {
                progress.Value = 0;
            }
        }
    }

    private FarmRow CreateFarmRow(ulong marchIndex, ulong hero1, ulong hero2, FarmProgressMode mode)
    {
        var root = new Border
        {
            CornerRadius = new Avalonia.CornerRadius(8),
            Padding = new Avalonia.Thickness(12),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Avalonia.Thickness(1),
            Background = Brush("CardGradientBrush")
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*,16,Auto") };

        var heroes = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        heroes.Children.Add(HeroIcon(hero1));
        if (hero2 != 0)
            heroes.Children.Add(HeroIcon(hero2));
        Grid.SetColumn(heroes, 0);
        grid.Children.Add(heroes);

        var title = new TextBlock { FontWeight = FontWeight.SemiBold };
        var target = new TextBlock { FontSize = 11, Classes = { "caption" } };
        var eta = new TextBlock { FontSize = 11, Classes = { "caption" } };
        var progress = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Height = 4,
            MinWidth = 220,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            Foreground = Brush(new FarmProgressState(mode).ForegroundBrushKey),
            Background = Brush("LineBrush")
        };

        var info = new StackPanel { Spacing = 2 };
        Grid.SetColumn(info, 2);
        info.Children.Add(title);
        info.Children.Add(target);
        info.Children.Add(eta);
        info.Children.Add(progress);
        grid.Children.Add(info);

        var recall = new Button
        {
            Content = Localizer.Instance["FarmRecall"],
            Width = 82,
            Height = 32,
            Tag = marchIndex,
            Classes = { "secondary" }
        };
        recall.Click += (_, _) => MarchRecallRequested?.Invoke(marchIndex);
        Grid.SetColumn(recall, 4);
        grid.Children.Add(recall);

        root.Child = grid;
        return new FarmRow
        {
            MarchIndex = marchIndex,
            Root = root,
            Heroes = heroes,
            Title = title,
            Target = target,
            Eta = eta,
            Progress = progress,
            Hero1 = hero1,
            Hero2 = hero2
        };
    }

    private void UpdateHeroes(FarmRow row, ulong hero1, ulong hero2)
    {
        if (row.Hero1 == hero1 && row.Hero2 == hero2)
            return;
        row.Hero1 = hero1;
        row.Hero2 = hero2;
        row.Heroes.Children.Clear();
        row.Heroes.Children.Add(HeroIcon(hero1));
        if (hero2 != 0)
            row.Heroes.Children.Add(HeroIcon(hero2));
    }

    private static DateTimeOffset? ParseUtc(string? value) =>
        value is not null && DateTimeOffset.TryParse(value,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed
            : null;

    private static string ResourceName(uint resourceType) => Localizer.Instance[resourceType switch
    {
        1 => "FarmFood",
        2 => "FarmWood",
        3 => "FarmSteel",
        4 => "FarmOil",
        _ => "FarmUnknownResource"
    }];

    private static string FormatEta(ulong seconds)
    {
        var span = TimeSpan.FromSeconds(seconds);
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes:00}:{span.Seconds:00}";
    }

    private static ulong GetUInt64(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.TryGetUInt64(out var result) ? result : 0
            : 0;

    private static uint GetUInt32(JsonElement element, string name) =>
        (uint)GetUInt64(element, name);

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private Border HeroIcon(ulong heroId)
    {
        var border = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new Avalonia.CornerRadius(22),
            ClipToBounds = true,
            BorderBrush = Brush("LineStrongBrush"),
            BorderThickness = new Avalonia.Thickness(1),
            Background = Brush("AccentLightBrush")
        };
        var portrait = Portraits.Hero(heroId);
        if (portrait is not null)
        {
            border.Child = new Image
            {
                Source = portrait,
                Width = 44,
                Height = 44,
                Stretch = Stretch.UniformToFill
            };
        }
        else
        {
            border.Child = new TextBlock
            {
                Text = FarmNameBook.Hero(heroId) is { Length: > 0 } name
                    ? name[..Math.Min(2, name.Length)].ToUpperInvariant()
                    : heroId.ToString(),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                FontSize = 11,
                FontWeight = FontWeight.Bold
            };
        }
        return border;
    }

    private static IBrush Brush(string key)
    {
        if (Avalonia.Application.Current?.TryFindResource(key, out var resource) == true && resource is IBrush brush)
            return brush;
        return Brushes.Transparent;
    }

    private void UpdatePausedButton(ulong pausedCount)
    {
        ResumePausedButton.IsVisible = pausedCount > 0;
        ResumePausedButton.Content = Localizer.Instance.Format("FarmResumeMarches", pausedCount);
    }

    private void UpdateMarchCountText() =>
        MarchCount.Text = _activeMarchCount == 1
            ? Localizer.Instance["FarmActiveMarchOne"]
            : Localizer.Instance.Format("FarmActiveMarchMany", _activeMarchCount);

    private static string LocalizedState(string state) => Localizer.Instance[state switch
    {
        "marching" => "FarmStateMarching",
        "returning" => "FarmStateReturning",
        "recalling" => "FarmStateRecalling",
        _ => "FarmStateMarching"
    }];

    private void UpdateLocalizedRow(FarmRow row)
    {
        row.Title.Text = Localizer.Instance.Format("FarmMarchTitle", row.MarchIndex, LocalizedState(row.State));
        row.Target.Text = row.TargetType == 5
            ? Localizer.Instance.Format("FarmGatheringTarget", ResourceName(row.ResourceType), row.ResourceLevel, row.TargetId)
            : Localizer.Instance.Format("FarmTargetType", row.TargetType, row.TargetId);
        if (row.Root.Child is Grid grid && grid.Children.OfType<Button>().FirstOrDefault() is { } recall)
            recall.Content = Localizer.Instance["FarmRecall"];
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        UpdateMarchCountText();
        UpdatePausedButton(_pausedMarchCount);
        foreach (var row in _rows.Values)
            UpdateLocalizedRow(row);
        RefreshEtaRows();
    }

    private void Settings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void RecallAll_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => RecallAllRequested?.Invoke();
    private void ResumePaused_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ResumePausedRequested?.Invoke();
    private void Close_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private sealed class FarmRow
    {
        public required ulong MarchIndex { get; init; }
        public required Border Root { get; init; }
        public required StackPanel Heroes { get; init; }
        public required TextBlock Title { get; init; }
        public required TextBlock Target { get; init; }
        public required TextBlock Eta { get; init; }
        public required ProgressBar Progress { get; init; }
        public required ulong Hero1 { get; set; }
        public required ulong Hero2 { get; set; }
        public string State { get; set; } = "marching";
        public uint TargetType { get; set; }
        public uint ResourceType { get; set; }
        public uint ResourceLevel { get; set; }
        public ulong TargetId { get; set; }
        public DateTimeOffset? Start { get; set; }
        public DateTimeOffset? End { get; set; }
        public DateTimeOffset? TimeoutEnd { get; set; }
        public double TimeoutTotalSeconds { get; set; }
    }
}
