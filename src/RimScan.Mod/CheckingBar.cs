using System.Threading;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>Shows how far the scan is. It covers the box in which the game says that it is loading.</summary>
internal sealed class CheckingBar : MonoBehaviour
{
    private const float Width = 520f, Height = 126f;

    private int done, found;
    private volatile string current = "";
    private volatile bool isClosed;

    public int Total { get; set; }

    /// <summary>Can be called from any thread.</summary>
    public void Advance(string mod, bool needsDecision)
    {
        current = mod;
        Interlocked.Increment(ref done);
        if (needsDecision)
            Interlocked.Increment(ref found);
    }

    /// <summary>The object itself is left alone, as only the main thread could destroy it.</summary>
    public void Close() => isClosed = true;

    public void Update()
    {
        if (isClosed)
            Destroy(gameObject);
#if SELFTEST
        if (!pictureTaken && done > Total / 2)
        {
            pictureTaken = true;
            Verse.ScreenshotTaker.TakeNonSteamShot("bar");
        }
#endif
    }

#if SELFTEST
    private bool pictureTaken;
#endif

    public void OnGUI()
    {
        if (isClosed)
            return;
        Texts texts = Startup.Texts;
        Draw.Begin();
        Rect box = Draw.Window(Width, Height), inside = box.ContractedBy(18f);
        Draw.Label(new Rect(inside.x, inside.y, inside.width, 30f), texts["Checking.Title"], Draw.Ink, big: true);
        Draw.Label(new Rect(inside.x, inside.y, inside.width, 30f), texts["Checking.Count", done, Total], Draw.InkSoft, TextAnchor.MiddleRight);
        var bar = new Rect(inside.x, inside.y + 36f, inside.width, 20f);
        Draw.Fill(bar, Draw.Edge);
        Draw.Fill(bar.ContractedBy(1f), Draw.Deep);
        Draw.Fill(new Rect(bar.x + 3f, bar.y + 3f, (bar.width - 6f) * done / Mathf.Max(1, Total), bar.height - 6f), Draw.Gold);
        var line = new Rect(inside.x, bar.yMax + 8f, inside.width, 24f);
        Draw.Label(line, Draw.Cut(Draw.Plain(current), inside.width * 0.55f), Draw.InkSoft);
        if (found > 0)
            Draw.Label(line, texts["Checking.Found", found], Draw.Yellow, TextAnchor.MiddleRight);
    }
}
