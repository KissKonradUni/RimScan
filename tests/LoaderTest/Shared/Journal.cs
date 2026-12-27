using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace RimScanTest;

/// <summary>Writes down what runs, when, and who called it. Each mod has its own copy, and both write into the same file.</summary>
internal static class Journal
{
    private static readonly string file = Environment.GetEnvironmentVariable("RIMSCAN_TEST_LOG") ?? "";

    /// <summary>What run.sh wants from this run.</summary>
    public static readonly string Mode = Environment.GetEnvironmentVariable("RIMSCAN_TEST_MODE") ?? "";

    public static void Write(string what)
    {
        if (file == "")
            return; // Not started by run.sh.
        double seconds = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
        string mod = Assembly.GetExecutingAssembly().GetName().Name!["RimScanTest".Length..];
        File.AppendAllText(file, $"{seconds,6:0.00}s  {mod,-6}  {what,-46} thread {Environment.CurrentManagedThreadId,-3} from {Caller()}\n");
    }

    /// <summary>The first method outside of this mod and of .NET itself.</summary>
    private static string Caller()
    {
        MethodBase? caller = new StackTrace().GetFrames().Select(f => f.GetMethod())
            .FirstOrDefault(m => m?.DeclaringType?.FullName is { } type && !type.StartsWith("RimScanTest", StringComparison.Ordinal) && !type.StartsWith("System.", StringComparison.Ordinal) && !type.StartsWith('<'));
        return caller == null ? "nobody known" : $"{caller.DeclaringType!.Name}.{caller.Name}";
    }
}
