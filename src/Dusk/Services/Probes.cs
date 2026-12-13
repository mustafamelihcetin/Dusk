using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Dusk.Core;

namespace Dusk.Services;

/// <summary>
/// Reads the machine for <see cref="Watch"/>: input idleness, screen-on requests,
/// processor and network load, and whether an app is running. No admin rights needed.
/// </summary>
public sealed class Probes
{
    private static readonly TimeSpan Tau = TimeSpan.FromSeconds(20);
    private readonly Smoother _cpu = new(Tau), _net = new(Tau);
    private ulong _idleT, _kernelT, _userT;
    private long _bytes = -1;
    private DateTime _lastUtc;

    public Probe Read(string? app, DateTime nowUtc)
    {
        var dt = _lastUtc == default ? TimeSpan.Zero : nowUtc - _lastUtc;
        _lastUtc = nowUtc;
        double cpu = _cpu.Add(CpuSample(), dt);
        double net = _net.Add(NetSample(dt), dt);
        bool running = app is not null && IsRunning(app);
        return new Probe(IdleFor(), DisplayHeld(), running, cpu, net);
    }

    public static bool IsRunning(string app)
    {
        var ps = Process.GetProcessesByName(app);
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }

    /// <summary>Apps with a visible window, for the picker: process name and window title.</summary>
    public static List<(string Name, string Title)> WindowedApps()
    {
        var self = Environment.ProcessId;
        var list = new List<(string, string)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == self || p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                    if (list.Exists(x => x.Item1.Equals(p.ProcessName, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add((p.ProcessName, p.MainWindowTitle));
                }
                catch (InvalidOperationException) { } // exited meanwhile
            }
        }
        list.Sort((a, b) => string.Compare(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    private static TimeSpan IdleFor()
    {
        var info = new LastInputInfo { cbSize = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        // Both counters are milliseconds since boot; unsigned math handles the 49-day wrap.
        uint ms = unchecked((uint)Environment.TickCount - info.dwTime);
        return TimeSpan.FromMilliseconds(ms);
    }

    /// <summary>True while any app asks Windows to keep the display on (video players, presentations).</summary>
    private static bool DisplayHeld()
    {
        const int SystemExecutionState = 16;
        const uint EsDisplayRequired = 0x2;
        return CallNtPowerInformation(SystemExecutionState, IntPtr.Zero, 0, out uint state, sizeof(uint)) == 0
               && (state & EsDisplayRequired) != 0;
    }

    private double CpuSample()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        ulong i = idle.Value, k = kernel.Value, u = user.Value;
        bool first = _kernelT == 0;
        ulong di = i - _idleT, dk = k - _kernelT, du = u - _userT;
        _idleT = i; _kernelT = k; _userT = u;
        if (first) return 100; // unknown yet: count as busy, never as quiet
        ulong total = dk + du; // kernel time includes idle time
        return total == 0 ? 0 : Math.Clamp(100.0 * (total - di) / total, 0, 100);
    }

    private double NetSample(TimeSpan dt)
    {
        long sum = 0;
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var s = n.GetIPStatistics();
                sum += s.BytesReceived + s.BytesSent;
            }
        }
        catch (NetworkInformationException) { return 0; }
        var prev = _bytes;
        _bytes = sum;
        if (prev < 0 || dt <= TimeSpan.Zero || sum < prev) return 1000; // unknown: count as busy
        return (sum - prev) / 1024.0 / dt.TotalSeconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint cbSize; public uint dwTime; }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime { public uint Low, High; public readonly ulong Value => ((ulong)High << 32) | Low; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputLength, out uint output, uint outputLength);
}
