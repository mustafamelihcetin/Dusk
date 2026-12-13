using System.Windows;
using Dusk.Core;
using Forms = System.Windows.Forms;

namespace Dusk;

/// <summary>Notification-area icon: shows time left, offers the common actions.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly TimerController _timer;
    private readonly Forms.ToolStripMenuItem _status, _show, _extend, _cancel, _quit;

    public event EventHandler? ShowRequested;
    public event EventHandler? QuitRequested;

    public TrayIcon(TimerController timer)
    {
        _timer = timer;
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/dusk.ico")).Stream;
        var menu = new Forms.ContextMenuStrip { ShowImageMargin = false };
        _status = new Forms.ToolStripMenuItem { Enabled = false };
        _show = new Forms.ToolStripMenuItem("", null, (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty));
        _extend = new Forms.ToolStripMenuItem("", null, (_, _) => _timer.Extend(10));
        _cancel = new Forms.ToolStripMenuItem("", null, (_, _) => _timer.Cancel("tray menu"));
        _quit = new Forms.ToolStripMenuItem("", null, (_, _) => QuitRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.AddRange(
        [
            _status,
            new Forms.ToolStripSeparator(),
            _show,
            _extend,
            _cancel,
            new Forms.ToolStripSeparator(),
            _quit,
        ]);

        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ShowRequested?.Invoke(this, EventArgs.Empty);
        };
        _timer.Changed += (_, _) => Refresh();
        ApplyTexts();
    }

    /// <summary>Re-reads every menu text; called again when the language changes.</summary>
    public void ApplyTexts()
    {
        _show.Text = Loc.TrayShow;
        _extend.Text = Loc.TrayExtend;
        _cancel.Text = Loc.TrayCancel;
        _quit.Text = Loc.TrayQuit;
        _lastText = "";
        Refresh();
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
        _status.Text = text.Replace("\n", " · ");
        _extend.Enabled = c is not null;
        _cancel.Enabled = _timer.IsRunning;
    }

    public void Balloon(string title, string text) =>
        _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
