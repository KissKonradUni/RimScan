using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using RimScan;
using UnityEngine;
using Verse;

namespace RimScanTest;

/// <summary>Stands for RimScan. It scans as early as possible, and asks the player later, when the game can draw a window.</summary>
internal static class Reached
{
    /// <summary>
    /// Before any code of the mods below. The game holds a lock here that its main thread needs for each frame, so a window would never
    /// be drawn, and the game would freeze. All that can be done is to scan, and to end the game.
    /// </summary>
    public static void FirstValue()
    {
        if (Journal.Mode == "")
            return;
        ScanTheOtherMod();
        if (Journal.Mode == "stop")
        {
            Journal.Write("ends the game at once");
            Process.GetCurrentProcess().Kill();
            Thread.Sleep(Timeout.Infinite);
        }
    }

    /// <summary>Before the constructors of the mods below. The game goes on drawing while this waits.</summary>
    public static void Constructor()
    {
        if (Journal.Mode is "hold" or "quit")
        {
            int frames = Time.frameCount;
            Finish.OnMainThread<TestWindow>();
            Journal.Write("holds loading");
            TestWindow.Answered.Wait();
            Journal.Write($"held: the game drew {Time.frameCount - frames} frames, the window {TestWindow.Drawn} times on thread {TestWindow.Thread}");
            if (Journal.Mode == "quit")
            {
                Journal.Write("never lets go, the main thread quits");
                Thread.Sleep(Timeout.Infinite);
            }
            Journal.Write("lets go");
        }
        Finish.AfterBoth();
    }

    /// <summary>The scanner needs System.Reflection.Metadata, which has to come from the game.</summary>
    private static void ScanTheOtherMod()
    {
        try
        {
            string mod = LoadedModManager.RunningMods.First(m => m.PackageId == "rimscan.test.second").RootDir;
            var watch = Stopwatch.StartNew();
            AssemblyFacts facts = AssemblyReader.Read(File.ReadAllBytes(Path.Combine(mod, "Assemblies", "RimScanTestSecond.dll")));
            bool found = facts.Facts.Any(f => f.Target == Early.FreePatch);
            System.Reflection.AssemblyName library = typeof(System.Reflection.Metadata.MetadataReader).Assembly.GetName();
            Journal.Write($"scan: {facts.Facts.Count} facts in {watch.ElapsedMilliseconds} ms, free patch found: {found}, {library.Name} {library.Version}");
        }
        catch (Exception e)
        {
            Journal.Write($"scan failed: {e.GetType().Name}: {e.Message}");
        }
    }
}
