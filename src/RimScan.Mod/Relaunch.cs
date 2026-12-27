using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace RimScan;

/// <summary>Starts the game again at a time when it cannot end normally, as its main thread waits for the one that RimScan stopped.</summary>
internal static class Relaunch
{
    /// <summary>The new game waits until the one with this number has ended. The game's own restart does the same.</summary>
    private const string WaitFor = "-WaitForExitingPid";

    /// <summary>Never returns.</summary>
    public static void AtOnce()
    {
        // The first one is the file that was started.
        var arguments = Environment.GetCommandLineArgs().Skip(1).Where(a => !a.StartsWith(WaitFor, StringComparison.OrdinalIgnoreCase)).Append($"{WaitFor}={Environment.ProcessId}");
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { WorkingDirectory = Environment.CurrentDirectory, UseShellExecute = false });
        End();
    }

    /// <summary>Ends the game without giving any other code a chance to run. Never returns.</summary>
    public static void End()
    {
        Process.GetCurrentProcess().Kill();
        Thread.Sleep(Timeout.Infinite);
    }
}
