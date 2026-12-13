using System.IO;
using System.IO.Pipes;
using System.Text;

namespace Dusk.Services;

/// <summary>
/// Lets a second launch (for example "Dusk.exe --in 30m" from a script) hand its
/// arguments to the Dusk that is already running. The pipe is per user session.
/// </summary>
public static class CommandPipe
{
    private static string Name => $"Dusk.Command.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    public static bool Send(string[] args)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            c.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(string.Join('\0', args));
            c.Write(bytes);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Listens forever on a background thread; <paramref name="received"/> runs there.</summary>
    public static void Listen(Action<string[]> received)
    {
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(Name, PipeDirection.In, 1);
                    s.WaitForConnection();
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    if (ms.Length > 64 * 1024) continue;
                    var text = Encoding.UTF8.GetString(ms.ToArray());
                    received(text.Length == 0 ? [] : text.Split('\0'));
                }
                catch (IOException e)
                {
                    Log.Write("Command pipe: " + e.Message);
                    Thread.Sleep(1000);
                }
            }
        }) { IsBackground = true, Name = "Dusk.Commands" }.Start();
    }
}
