using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using UnityEngine;
using Verse;
using Waylith;
using Waylith.Rendering;

namespace RimScan;

/// <summary>Mods are loaded on a thread of their own, but only the main thread can draw, and only it can end the game without a crash.</summary>
internal static class MainThread
{
    /// <summary>One file usually takes a few milliseconds. The player should never wait long, not even for a broken one.</summary>
    private static readonly TimeSpan maxWait = TimeSpan.FromSeconds(3);

    /// <summary>Puts something on the screen. The game calls its OnGUI from now on, on the main thread.</summary>
    public static T Show<T>(Action<T> prepare) where T : MonoBehaviour
    {
        var holder = new GameObject("RimScan");
        holder.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(holder);
        T shown = holder.AddComponent<T>();
        prepare(shown);
        holder.SetActive(true);
        return shown;
    }

    /// <summary>Ends the game. Never returns, so that loading does not go on until then.</summary>
    public static void Quit(bool restart)
    {
        Show<Quitter>(q => q.Restart = restart);
        Thread.Sleep(Timeout.Infinite);
    }

    private sealed class Quitter : MonoBehaviour
    {
        public bool Restart { get; set; }

        public void Update()
        {
#if !SELFTEST
            if (Restart)
                RestartManager.RequestRestart();
#endif
            EndGame();
        }
    }

    /// <summary>
    /// Ends the game while it is still loading. Only on the main thread. The game would free the memory of its native libraries, although its
    /// threads still load sounds with it, and that crashes about every fourth time. So these get nothing new to do, and may finish first.
    /// </summary>
    public static void EndGame()
    {
        AssetPrefetcher.Drain();
        // Private to the game. If it is gone after an update, there is no waiting, and everything is as it was without this.
        FieldInfo? workers = typeof(AssetPrefetcher).GetField("_workers", BindingFlags.Static | BindingFlags.NonPublic);
        var watch = Stopwatch.StartNew();
        while (workers?.GetValue(null) is int and > 0 && watch.Elapsed < maxWait)
            Thread.Sleep(5);
        Root.Shutdown();
    }
}
