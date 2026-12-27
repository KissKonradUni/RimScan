using System;
using System.Threading;
using UnityEngine;
using Verse;
using Waylith;

namespace RimScan;

/// <summary>Mods are loaded on a thread of their own, but only the main thread can draw, and only it can end the game without a crash.</summary>
internal static class MainThread
{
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
            Root.Shutdown();
        }
    }
}
