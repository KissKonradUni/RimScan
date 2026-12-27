// Only starts a program, which does not exist. Together with Network.dll it is "download and execute".
using System.Diagnostics;

namespace Starter;

public static class Runner
{
    public static void Run() => Process.Start("example-that-does-not-exist");
}
