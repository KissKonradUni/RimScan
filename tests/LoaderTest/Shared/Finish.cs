using System;
using System.Threading;
using UnityEngine;
using Verse;

namespace RimScanTest;

internal static class Finish
{
    /// <summary>Ends the game once the constructors of both mods have run. The rest of loading has no more answers.</summary>
    public static void AfterBoth()
    {
        const string counter = "RIMSCAN_TEST_CONSTRUCTORS";
        if (Journal.Mode == "")
            return;
        string before = Environment.GetEnvironmentVariable(counter) ?? "";
        Environment.SetEnvironmentVariable(counter, before + "x");
        if (before == "x")
        {
            Journal.Write("both constructors ran, the end");
            OnMainThread<Quitter>();
            Thread.Sleep(Timeout.Infinite);
        }
    }

    /// <summary>
    /// Mods are loaded on a thread of their own. Ending the game from there crashes it, as the main thread is still drawing. A component
    /// runs on the main thread.
    /// </summary>
    public static void OnMainThread<T>() where T : MonoBehaviour
    {
        var holder = new GameObject("RimScanTest");
        UnityEngine.Object.DontDestroyOnLoad(holder);
        holder.AddComponent<T>();
    }

    private sealed class Quitter : MonoBehaviour
    {
        public void Update() => Root.Shutdown();
    }
}
