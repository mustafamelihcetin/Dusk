using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Dusk.Core;

namespace Dusk;

public partial class MainWindow : Window
{
    private readonly TimerController _timer;
    private Settings _settings;
    private PowerAction _action;
    private bool _showClock;
    private TriggerKind _trigger;
    private string? _app;
    private bool _loading = true;

    /// <summary>Set by the app when it really wants to quit (tray "Çık").</summary>
    public bool AllowClose { get; set; }

    /// <summary>Raised when the window hides to the tray while a timer runs.</summary>
    public event EventHandler? HiddenToTray;

    public MainWindow(TimerController timer, Settings settings)
    {
        InitializeComponent();
        _timer = timer;
        _settings = settings;
        _action = settings.Action;
        _showClock = settings.ShowClockTime;

        foreach (var a in Enum.GetValues<PowerAction>())
        {
            ActionBar.ColumnDefinitions.Add(new ColumnDefinition());
            var rb = new RadioButton
            {
                Tag = a,
                GroupName = "action",
                Style = (Style)FindResource("SegmentStyle"),
                IsChecked = a == _action,
            };
            rb.Checked += (_, _) => { _action = a; Refresh(); if (!_loading) Schedule_Edited(rb, new RoutedEventArgs()); };
            Grid.SetColumn(rb, ActionBar.Children.Count);
            ActionBar.Children.Add(rb);
        }
        foreach (var k in Enum.GetValues<TriggerKind>())
            TriggerBox.Items.Add(new ComboBoxItem { Tag = k });
        for (int i = 0; i < 7; i++)
        {
            // Monday first, as on Turkish and most European calendars.
            var day = (DayOfWeek)((i + 1) % 7);
            var chip = new ToggleButton
            {
                Tag = day, Padding = new Thickness(0), Width = 36, Height = 28, Margin = new Thickness(0, 0, 4, 0),
                FontSize = 11, IsChecked = settings.Schedule.On(day), MinWidth = 0,
            };
            chip.Click += Schedule_Edited;
            DayChips.Children.Add(chip);
        }
        ScheduleBox.IsChecked = settings.Schedule.Enabled;
        ScheduleTime.Text = $"{settings.Schedule.MinuteOfDay / 60:00}:{settings.Schedule.MinuteOfDay % 60:00}";
        _trigger = settings.Trigger;
        _app = settings.App;
        ApplyTexts();
        TriggerBox.SelectedIndex = (int)_trigger;
        _loading = false;
        if (settings.Force || settings.Trigger != TriggerKind.Timer || settings.Schedule.Enabled)
            MorePanel.Visibility = Visibility.Visible;

        Dial.Minutes = settings.Minutes;
        ForceBox.IsChecked = settings.Force;
        Dial.CenterClicked += (_, _) => { _showClock = !_showClock; Refresh(); };
        DependencyPropertyDescriptor.FromProperty(Controls.Dial.MinutesProperty, typeof(Controls.Dial))
            .AddValueChanged(Dial, (_, _) => Refresh());

        _timer.Changed += (_, _) => Refresh();
        _timer.Ended += (_, reason) => ShowNotice(reason);
        _timer.Failed += (_, msg) => ShowNotice(Loc.Failed(msg));

        Loaded += (_, _) => Refresh();
    }

    /// <summary>Raised after the user switches the interface language.</summary>
    public event EventHandler? LanguageChanged;

    private void ApplyTexts()
    {
        for (int i = 0; i < ActionBar.Children.Count; i++)
        {
            var rb = (RadioButton)ActionBar.Children[i];
            var label = Loc.Label((PowerAction)rb.Tag);
            rb.Content = label;
            // Columns share the width in proportion to their labels, so long
            // labels ("Yeniden başlat") get room without truncation.
            ActionBar.ColumnDefinitions[i].Width = new GridLength(label.Length + 4, GridUnitType.Star);
        }
        LangButton.Content = Loc.OtherLanguage;
        RefreshMore();
        LangButton.ToolTip = Loc.OtherLanguageTip;
        Preset15.Content = TimeText.Duration(15);
        Preset30.Content = TimeText.Duration(30);
        Preset60.Content = TimeText.Duration(60);
        Preset120.Content = TimeText.Duration(120);
        ExtendButton.Content = Loc.Extend10;
        ExtendButton.ToolTip = Loc.Extend10Tip;
        CancelButton.Content = Loc.Cancel;
        ForceBox.Content = Loc.Force;
        ForceBox.ToolTip = Loc.ForceTip;
        ForceNote.Text = Loc.ForceNote;
        foreach (ComboBoxItem item in TriggerBox.Items) item.Content = Loc.Trigger((TriggerKind)item.Tag);
        AutomationProperties.SetName(TriggerBox, Loc.TriggerName);
        AutomationProperties.SetName(AppBox, Loc.ChooseApp);
        if (AppBox.Items.Count == 0) FillApps();
        ScheduleBox.Content = Loc.ScheduleBox;
        ScheduleBox.ToolTip = Loc.ScheduleTip;
        foreach (ToggleButton chip in DayChips.Children) chip.Content = Loc.Day((DayOfWeek)chip.Tag);
        RefreshSchedule();
        AutomationProperties.SetName(ActionBar, Loc.WhatToDo);
        AutomationProperties.SetName(Dial, Loc.DialName);
        AutomationProperties.SetHelpText(Dial, Loc.DialHelp);
    }

    public Settings CurrentSettings => _settings with
    {
        Action = _action,
        Minutes = Dial.Minutes,
        Force = ForceBox.IsChecked == true,
        ShowClockTime = _showClock,
        Trigger = _trigger,
        App = _app,
        Schedule = ReadSchedule() ?? _settings.Schedule,
    };

    /// <summary>The schedule as typed, or null while the time is unreadable.</summary>
    private Schedule? ReadSchedule()
    {
        var parts = ScheduleTime.Text.Trim().Replace('.', ':').Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m)
            || h is < 0 or > 23 || m is < 0 or > 59) return null;
        int days = 0;
        foreach (ToggleButton chip in DayChips.Children)
            if (chip.IsChecked == true) days |= 1 << (int)(DayOfWeek)chip.Tag;
        return new Schedule { Enabled = ScheduleBox.IsChecked == true, Action = _action, MinuteOfDay = h * 60 + m, Days = days };
    }

    private void Schedule_Edited(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (ReadSchedule() is { } s)
        {
            ScheduleTime.Text = $"{s.MinuteOfDay / 60:00}:{s.MinuteOfDay % 60:00}";
            _settings = CurrentSettings;
            _settings.Save(Settings.DefaultPath);
            _timer.SetSchedule(s);
        }
        RefreshSchedule();
    }

    private void RefreshSchedule()
    {
        var s = ReadSchedule();
        ScheduleTime.IsEnabled = ScheduleBox.IsChecked == true;
        DayChips.Visibility = ScheduleBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ScheduleNote.Text = ScheduleBox.IsChecked != true ? ""
            : s is null ? Loc.ScheduleBadTime
            : s.Next(DateTime.Now) is { } next ? Loc.ScheduleNext(s.Action, $"{Loc.Day(next.DayOfWeek)} {TimeText.TimeOfDay(next)}")
            : Loc.ScheduleNone;
        ScheduleNote.Visibility = ScheduleNote.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Trigger_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (TriggerBox.SelectedItem is ComboBoxItem { Tag: TriggerKind k }) _trigger = k;
        Refresh();
    }

    private void FillApps()
    {
        AppBox.Items.Clear();
        foreach (var (name, title) in Services.Probes.WindowedApps())
            AppBox.Items.Add(new ComboBoxItem { Tag = name, Content = $"{title}  ({name})" });
        foreach (ComboBoxItem item in AppBox.Items)
            if (string.Equals((string)item.Tag, _app, StringComparison.OrdinalIgnoreCase)) { AppBox.SelectedItem = item; break; }
    }

    private void AppBox_Opened(object? sender, EventArgs e) => FillApps();

    private void AppBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (AppBox.SelectedItem is ComboBoxItem { Tag: string name }) _app = name;
        Refresh();
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        MorePanel.Visibility = MorePanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        RefreshMore();
    }

    private void RefreshMore()
    {
        bool open = MorePanel.Visibility == Visibility.Visible;
        MoreButton.Content = (open ? "▴ " : "▾ ") + Loc.MoreOptions;
        AutomationProperties.SetName(MoreButton, Loc.MoreOptions);
    }

    private void Lang_Click(object sender, RoutedEventArgs e)
    {
        Loc.Current = Loc.Current == Lang.Tr ? Lang.En : Lang.Tr;
        _settings = CurrentSettings with { Language = Loc.Current };
        _settings.Save(Settings.DefaultPath);
        ApplyTexts();
        Refresh();
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        var running = _timer.Current;
        bool isRunning = _timer.IsRunning;
        var watch = _timer.Watching;
        var trigger = watch?.Kind ?? _trigger;
        TriggerBox.IsEnabled = !isRunning;
        if (TriggerBox.SelectedIndex != (int)trigger) TriggerBox.SelectedIndex = (int)trigger;
        // While waiting for a condition there is nothing to extend yet; cancel takes the whole row.
        bool waitingOnly = watch is not null && running is null;
        ExtendButton.Visibility = waitingOnly ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(CancelButton, waitingOnly ? 0 : 2);
        Grid.SetColumnSpan(CancelButton, waitingOnly ? 3 : 1);
        AppBox.Visibility = trigger == TriggerKind.AppExit ? Visibility.Visible : Visibility.Collapsed;
        AppBox.IsEnabled = !isRunning;
        Dial.Visibility = trigger == TriggerKind.AppExit ? Visibility.Hidden : Visibility.Visible;
        Presets.Visibility = isRunning || trigger == TriggerKind.AppExit ? Visibility.Collapsed : Visibility.Visible;
        ScheduleRow.IsEnabled = DayChips.IsEnabled = !isRunning;
        var nowLocal = DateTime.Now;

        Dial.IsRunning = isRunning;
        ActionBar.IsEnabled = !isRunning;
        StartButton.Visibility = isRunning ? Visibility.Collapsed : Visibility.Visible;
        RunningButtons.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        ForceBox.IsEnabled = !isRunning;

        if (watch is not null && running is null)
        {
            Dial.FractionLeft = watch.FractionLeft;
            var span = TimeText.Duration((int)Math.Round(watch.Need.TotalMinutes));
            BigText.Text = watch.Kind == TriggerKind.AppExit ? Loc.Watching : TimeText.Clock(watch.Need - watch.Held);
            SubText.Text = Loc.HappensWhen(watch.Action, watch.Kind, span, watch.App);
            HintText.Text = watch.Kind switch
            {
                TriggerKind.Idle => Loc.IdleHint,
                TriggerKind.Quiet => Loc.QuietHint(_timer.LastProbe.CpuPercent, _timer.LastProbe.NetKBps),
                _ => Loc.AppHint,
            };
            Title = $"{Loc.Watching} · Dusk";
        }
        else if (running is not null)
        {
            var now = DateTime.UtcNow;
            Dial.FractionLeft = running.FractionLeft(now);
            var left = TimeText.Clock(running.Remaining(now));
            var at = TimeText.At(running.TargetUtc.ToLocalTime(), nowLocal);
            if (_showClock)
            {
                BigText.Text = TimeText.TimeOfDay(running.TargetUtc.ToLocalTime());
                SubText.Text = Loc.HappensIn(running.Action, left);
            }
            else
            {
                BigText.Text = left;
                SubText.Text = Loc.HappensAt(running.Action, at);
            }
            HintText.Text = "";
            Title = $"{left} · Dusk";
        }
        else if (_trigger != TriggerKind.Timer)
        {
            var span = TimeText.Duration(Dial.Minutes);
            BigText.Text = _trigger == TriggerKind.AppExit ? (_app ?? "") : span;
            SubText.Text = _trigger == TriggerKind.AppExit && _app is null ? Loc.ChooseApp
                : Loc.HappensWhen(_action, _trigger, span, _app);
            HintText.Text = "";
            StartButton.Content = Loc.StartWatching;
            StartButton.IsEnabled = _trigger != TriggerKind.AppExit || _app is not null;
            Title = "Dusk";
        }
        else
        {
            StartButton.IsEnabled = true;
            var target = nowLocal.AddMinutes(Dial.Minutes);
            var duration = TimeText.Duration(Dial.Minutes);
            if (_showClock)
            {
                BigText.Text = TimeText.TimeOfDay(target);
                SubText.Text = Loc.HappensIn(_action, duration);
            }
            else
            {
                BigText.Text = duration;
                SubText.Text = Loc.HappensAt(_action, TimeText.At(target, nowLocal));
            }
            HintText.Text = _showClock ? Loc.HintToDuration : Loc.HintToClock;
            StartButton.Content = Loc.StartButton(_action, duration);
            Title = "Dusk";
        }
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        Dial.Minutes = int.Parse((string)((Button)sender).Tag);
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        Notice.Visibility = Visibility.Collapsed;
        _settings = CurrentSettings;
        bool force = ForceBox.IsChecked == true;
        if (_trigger == TriggerKind.Timer)
        {
            _timer.Start(_action, Dial.Minutes, force);
            return;
        }
        var error = _timer.StartWatch(new Watch(_action, _trigger, TimeSpan.FromMinutes(Dial.Minutes), _app), force);
        if (error is not null) { ShowNotice(error); FillApps(); }
    }

    private void Extend_Click(object sender, RoutedEventArgs e) => _timer.Extend(10);

    private void Cancel_Click(object sender, RoutedEventArgs e) => _timer.Cancel("main window");

    public void ShowNotice(string? text)
    {
        if (string.IsNullOrEmpty(text)) { Notice.Visibility = Visibility.Collapsed; return; }
        Notice.Text = text;
        Notice.Visibility = Visibility.Visible;
    }

    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;  // Windows only lets the foreground app steal focus;
        Topmost = false; // this nudge brings us forward reliably.
        Focus();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (AllowClose) return;
        if (_timer.IsRunning)
        {
            // A running timer keeps going quietly in the tray.
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
        }
    }
}
