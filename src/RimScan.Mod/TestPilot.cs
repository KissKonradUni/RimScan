#if SELFTEST
using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>Only in test builds: takes pictures and presses buttons, by what tools/mod.sh wants. One step each second.</summary>
internal sealed class TestPilot : MonoBehaviour
{
    private static readonly Queue<string> steps = new((Environment.GetEnvironmentVariable("RIMSCAN_TEST_STEPS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries));
    private static float next = -1f;

    /// <summary>In the warning window.</summary>
    public static void Fly(WarningWindow window)
    {
        if (Event.current.type == EventType.repaint)
            Step(window.Do);
    }

    /// <summary>In the main menu, for the settings page.</summary>
    public void Update()
    {
        if (LongEventHandler.AnyEventNowOrWaiting || Find.UIRoot is not UIRoot_Entry)
            return;
        Step(step =>
        {
            RimScanMod mod = LoadedModManager.GetMod<RimScanMod>();
            if (step == "settings")
                Find.WindowStack.Add(new Dialog_ModSettings(mod));
            else if (step == "close")
                Root.Shutdown();
            else
                mod.Page.Do(step);
        });
    }

    private static void Step(Action<string> act)
    {
        if (next < 0f)
            next = Time.realtimeSinceStartup + 1.5f;
        if (Time.realtimeSinceStartup < next || steps.Count == 0)
            return;
        next = Time.realtimeSinceStartup + 1f;
        string step = steps.Dequeue();
        Log.Message("[RimScan test] " + step);
        if (step.StartsWith("shot:", StringComparison.Ordinal))
            ScreenshotTaker.TakeNonSteamShot(step["shot:".Length..]);
        else
            act(step);
    }
}
#endif
