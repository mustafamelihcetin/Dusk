using System.Threading;
using System.Windows;
using Dusk.Core;
using Dusk.Services;

namespace Dusk;

public partial class App : Application
{
    private const string MutexName = @"Local\Dusk.SingleInstance";
    private const string ActivateEventName = @"Local\Dusk.Activate";

    private Mutex? _mutex;
    private EventWaitHandle? _activate;
    private TimerController? _timer;
    private TrayIcon? _tray;
    private MainWindow? _main;
    private WarningWindow? _warning;
    private bool _toldAboutTray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        BrandAccent.Follow(this);

        // One Dusk at a time: a second launch just brings the first forward.
        _mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // A command ("--in 30m", "--cancel") goes to the running Dusk; a plain launch brings it forward.
            if (e.Args.Length == 0 || !CommandPipe.Send(e.Args))
                try { EventWaitHandle.OpenExisting(ActivateEventName).Set(); } catch (WaitHandleCannotBeOpenedException) { }
            Shutdown();
            return;
        }
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        new Thread(() =>
        {
            while (_activate.WaitOne()) Dispatcher.BeginInvoke(() => _main?.BringToFront());
        }) { IsBackground = true, Name = "Dusk.Activate" }.Start();

        var options = StartupOptions.Parse(e.Args, Environment.GetEnvironmentVariable);
        PowerService.DryRun = options.DryRun;

        var settings = Settings.Load(Settings.DefaultPath);
        // Language: command line, then the in-app choice, then Windows.
        if ((options.Language ?? settings.Language) is { } lang) Loc.Current = lang;
        _timer = new TimerController();
        _main = new MainWindow(_timer, settings);
        _timer.SetSchedule(settings.Schedule);
        _tray = new TrayIcon(_timer);

        _tray.ShowRequested += (_, _) => _main.BringToFront();
        _tray.QuitRequested += (_, _) => Quit();
        _timer.Warning += (_, _) => ShowWarning();
        _timer.Ended += (_, reason) =>
        {
            if (reason is not null && !_main.IsVisible) _tray.Balloon("Dusk", reason);
        };
        _timer.Failed += (_, msg) =>
        {
            _main.BringToFront();
            _tray.Balloon(Loc.FailedTitle, msg);
        };
        _main.HiddenToTray += (_, _) =>
        {
            if (_toldAboutTray) return;
            _toldAboutTray = true;
            _tray.Balloon(Loc.BackgroundTitle, Loc.BackgroundText);
        };
        _main.LanguageChanged += (_, _) => _tray.ApplyTexts();
        _timer.Scheduled += (_, text) => _tray.Balloon("Dusk", text);
        CommandPipe.Listen(args => Dispatcher.BeginInvoke(() => Run(Command.Parse(args), fromOutside: true)));
        _main.Closed += (_, _) => Quit();

        if (PowerService.DryRun)
            _main.ShowNotice(Loc.DryRunBanner);
        var command = Command.Parse(e.Args);
        if (!command.Tray && !Autostart.StartedAtSignIn) _main.Show();
        else AutoUpdate.Start(); // no window will load to start it
        Run(command, fromOutside: false);
    }

    /// <summary>Carries out a command-line request, from this launch or a later one.</summary>
    private void Run(Command c, bool fromOutside)
    {
        if (_timer is null || _main is null) return;
        if (c.Error is not null)
        {
            Log.Write("Command refused: " + c.Error);
            _main.BringToFront();
            _main.ShowNotice(c.Error);
            return;
        }
        if (c.Cancel) _timer.Cancel("command line");
        string? error = null;
        if (c.Kind != TriggerKind.Timer)
            error = _timer.StartWatch(new Watch(c.Action, c.Kind, c.Span, c.App), c.Force);
        else if (c.Starts)
            _timer.StartSpan(c.Action, c.TimerSpan(DateTime.Now), c.Force, "command line");
        if (error is not null) { _main.BringToFront(); _main.ShowNotice(error); }
        else if (fromOutside && !c.Starts && !c.Cancel && !c.Tray) _main.BringToFront();
    }

    private void ShowWarning()
    {
        if (_warning is { IsLoaded: true }) return;
        _warning = new WarningWindow(_timer!);
        _warning.Closed += (_, _) => _warning = null;
        _warning.Show(); // shown on top, but deliberately not activated
    }

    private void Quit()
    {
        if (_main is not null)
        {
            _main.CurrentSettings.Save(Settings.DefaultPath);
            _main.AllowClose = true;
        }
        _timer?.Cancel("app quit");
        _tray?.Dispose();
        _tray = null;
        _main?.Close();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Windows is shutting down on its own; leave quietly.
        _main?.CurrentSettings.Save(Settings.DefaultPath);
        _tray?.Dispose();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
