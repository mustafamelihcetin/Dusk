using System.Windows;
using Dusk.Core;
using Forms = System.Windows.Forms;

namespace Dusk;

/// <summary>Notification-area icon: shows time left, offers the common actions.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly TimerController _timer;
    private TrayMenu? _menu;

    public event EventHandler? ShowRequested;
    public event EventHandler? QuitRequested;

    public TrayIcon(TimerController timer)
    {
        _timer = timer;
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/dusk.ico")).Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Visible = true,
        };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ShowRequested?.Invoke(this, EventArgs.Empty);
            else if (e.Button == Forms.MouseButtons.Right) OpenMenu();
        };
        _timer.Changed += (_, _) => Refresh();
        ApplyTexts();
    }

    /// <summary>Re-reads the tooltip; called again when the language changes. The menu is built fresh on each open.</summary>
    public void ApplyTexts()
    {
        _lastText = "";
        Refresh();
    }

    private void OpenMenu()
    {
        var c = _timer.Current;
        TrayMenu.Open(ref _menu, new TrayMenu("Dusk", "pack://application:,,,/Assets/dusk.ico", _lastText.Replace("Dusk · ", "").Replace("\n", " · "),
        [
            new("\uE8A7", Loc.TrayShow, () => ShowRequested?.Invoke(this, EventArgs.Empty)),
            new("\uE710", Loc.TrayExtend, () => _timer.Extend(10), c is not null),
            new("\uE711", Loc.TrayCancel, () => _timer.Cancel("tray menu"), _timer.IsRunning),
            null,
            new("\uE8BB", Loc.TrayQuit, () => QuitRequested?.Invoke(this, EventArgs.Empty)),
        ]));
    }

    private string _lastText = "";

    private void Refresh()
    {
        var c = _timer.Current;
        string text;
        if (c is null && _timer.Watching is { } w)
        {
            var span = TimeText.Duration((int)Math.Round(w.Need.TotalMinutes));
            text = $"Dusk · {Loc.Watching}\n{Loc.HappensWhen(w.Action, w.Kind, span, w.App)}";
            if (text.Length > 127) text = text[..127];
        }
        else if (c is null)
        {
            text = Loc.TrayIdle;
        }
        else
        {
            var at = TimeText.At(c.TargetUtc.ToLocalTime(), DateTime.Now);
            // Tooltips are limited to 127 characters; this stays well under.
            text = $"Dusk · {Loc.Left(TimeText.Clock(c.Remaining(DateTime.UtcNow)))}\n{Loc.HappensAt(c.Action, at)}";
        }
        if (text == _lastText) return;
        _lastText = text;
        _icon.Text = text;
    }

    public void Balloon(string title, string text) =>
        _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
