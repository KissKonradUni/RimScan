using System;
using System.Threading;
using UnityEngine;
using Verse;

namespace RimScanTest;

/// <summary>
/// A window in the look of the game, while loading is on hold. The game draws its loading screen at the same time, so this covers it.
/// There are no Defs, no translations and no window list yet. Everything in the game that asks where the mouse is needs that list,
/// Widgets.ButtonText too, so this has its own button and scroll view.
/// </summary>
internal sealed class TestWindow : MonoBehaviour
{
    private const float Seconds = 4f;

    public static readonly ManualResetEventSlim Answered = new();
    public static int Drawn { get; private set; }
    public static int Thread { get; private set; }

    private float start = -1f;
    private bool pictureTaken, failed;
    private Vector2 scroll;

    public void OnGUI()
    {
        if (Answered.IsSet && Journal.Mode != "quit")
            return;
        if (Drawn++ == 0)
            (Thread, start) = (Environment.CurrentManagedThreadId, Time.realtimeSinceStartup);
        try
        {
            GUI.depth = 0;
            Verse.UI.ApplyUIScale();
            Draw();
        }
        catch (Exception e) when (!failed)
        {
            failed = true;
            Journal.Write($"the window failed: {e.GetType().Name}: {e.Message}");
            Answered.Set();
        }
    }

    public void Update()
    {
        if (start < 0f || Answered.IsSet)
            return;
        float passed = Time.realtimeSinceStartup - start;
        if (!pictureTaken && passed > Seconds / 2f)
        {
            pictureTaken = true;
            ScreenshotTaker.TakeNonSteamShot("window");
        }
        if (passed > Seconds)
            Answer(quit: Journal.Mode == "quit");
    }

    private static void Answer(bool quit)
    {
        Answered.Set();
        if (quit)
            Root.Shutdown();
    }

    private void Draw()
    {
        Widgets.DrawBoxSolid(new Rect(0f, 0f, Verse.UI.screenWidth, Verse.UI.screenHeight), new Color(0.08f, 0.08f, 0.09f));
        var window = new Rect(Verse.UI.screenWidth / 2f - 380f, Verse.UI.screenHeight / 2f - 220f, 760f, 440f);
        Widgets.DrawWindowBackground(window);
        Rect inside = window.ContractedBy(18f);

        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inside.x, inside.y, inside.width, 34f), "RimScan: loading is on hold");
        Text.Font = GameFont.Small;
        Widgets.Label(new Rect(inside.x, inside.y + 38f, inside.width, 24f), "This is only a test. It closes itself.");

        var list = new Rect(inside.x, inside.y + 74f, inside.width, 270f);
        scroll = GUI.BeginScrollView(list, scroll, new Rect(0f, 0f, list.width - 20f, 6 * 84f));
        for (int i = 0; i < 6; i++)
        {
            var row = new Rect(0f, i * 84f, list.width - 20f, 78f);
            Widgets.DrawMenuSection(row);
            GUI.color = i == 0 ? new Color(0.95f, 0.35f, 0.3f) : new Color(0.95f, 0.75f, 0.3f);
            Widgets.Label(new Rect(row.x + 10f, row.y + 8f, 110f, 24f), i == 0 ? "CRITICAL" : "SUSPICIOUS");
            GUI.color = Color.white;
            Widgets.Label(new Rect(row.x + 120f, row.y + 8f, 400f, 24f), $"Example mod {i + 1} (example.mod{i + 1})");
            Button(new Rect(row.xMax - 340f, row.y + 40f, 130f, 30f), "Trust this version");
            Button(new Rect(row.xMax - 200f, row.y + 40f, 90f, 30f), "Allow once");
            Button(new Rect(row.xMax - 100f, row.y + 40f, 90f, 30f), "Disable");
        }
        GUI.EndScrollView();

        if (Button(new Rect(inside.xMax - 330f, inside.yMax - 36f, 160f, 36f), "Go on"))
            Answer(quit: false);
        if (Button(new Rect(inside.xMax - 160f, inside.yMax - 36f, 160f, 36f), "Quit the game"))
            Answer(quit: true);
    }

    private static bool Button(Rect rect, string label)
    {
        bool isOver = rect.Contains(Event.current.mousePosition);
        Widgets.DrawAtlas(rect, isOver && Input.GetMouseButton(0) ? Widgets.ButtonBGAtlasClick : Widgets.ButtonBGAtlas);
        if (isOver)
            Widgets.DrawBoxSolid(rect.ContractedBy(1f), new Color(1f, 1f, 1f, 0.08f));
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, label);
        Text.Anchor = TextAnchor.UpperLeft;
        return GUI.Button(rect, "", GUIStyle.none);
    }
}
