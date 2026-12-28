using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>Asks what should happen to the mods that can do something unusual. Loading waits until everything is decided.</summary>
internal sealed class WarningWindow : MonoBehaviour
{
    private const float MaxWidth = 1100f, HeaderHeight = 84f, FooterHeight = 64f, RowHeight = 46f, Space = 18f, Indent = 44f, NameWidth = 250f;

    private readonly ManualResetEventSlim answered = new();
    private List<Decision> decisions = new();
    private IReadOnlyList<string> above = Array.Empty<string>();
    private Decision? open;
    private ModDetails? details;
    private Vector2 scroll;

    private static Texts Texts => Startup.Texts;

    public void Open(List<Decision> mods, IReadOnlyList<string> modsAbove)
    {
        (decisions, above) = (mods, modsAbove);
        // A single mod has nothing to compare with, so its details are open from the start.
        if (mods.Count == 1)
            Toggle(mods[0]);
    }

    /// <summary>For the thread that loads the mods.</summary>
    public void WaitForAnswer() => answered.Wait();

    public void OnGUI()
    {
        if (answered.IsSet)
            return;
        Draw.Begin();
        float width = Mathf.Min(MaxWidth, Verse.UI.screenWidth - 40f), content = ListHeight(width);
        float height = Mathf.Min(HeaderHeight + content + FooterHeight, Verse.UI.screenHeight - 60f);
        Rect window = Draw.Window(width, height);
        Header(new Rect(window.x + 1f, window.y + 1f, width - 2f, HeaderHeight - 1f));
        List(new Rect(window.x + 1f, window.y + HeaderHeight, width - 2f, height - HeaderHeight - FooterHeight), content);
        Footer(new Rect(window.x + 1f, window.yMax - FooterHeight, width - 2f, FooterHeight - 1f));
#if SELFTEST
        TestPilot.Fly(this);
#endif
    }

    private void Header(Rect rect)
    {
        bool isFirstTime = !decisions.Any(d => d.Question.IsUpdate);
        List<string> heldBack = decisions.Where(d => d.IsHeldBack).Select(d => Draw.Plain(d.Name)).ToList();
        string title = heldBack.Count > 0 ? "Restarted.Title" : isFirstTime ? "Warning.Title" : "Warning.TitleChanged";
        Draw.Fill(rect, Draw.Bar);
        Draw.Fill(new Rect(rect.x, rect.yMax, rect.width, 1f), Draw.Edge);
        var inside = new Rect(rect.x + Space, rect.y + 10f, rect.width - 2f * Space, rect.height - 16f);
        string decided = Texts["Warning.Decided", decisions.Count(d => d.Choice != Choice.None), decisions.Count];
        float decidedWidth = Draw.WidthOf(decided);
        Draw.Label(new Rect(inside.x, inside.y, inside.width, 30f), Texts[title], Draw.Ink, big: true);
        // If something can start before RimScan, "none of these has started yet" may not be true.
        string about = heldBack.Count > 0 ? Texts["Restarted.About", string.Join(", ", heldBack)]
            : above.Count > 0 ? Texts["Warning.NotFirst", Draw.Plain(string.Join(", ", above))] : Texts[isFirstTime ? "Warning.About" : "Warning.AboutChanged"];
        Draw.Label(new Rect(inside.x, inside.y + 28f, inside.width - decidedWidth - 20f, inside.height - 28f), about, above.Count > 0 && heldBack.Count == 0 ? Draw.Yellow : Draw.InkSoft, TextAnchor.UpperLeft);
        Draw.Label(inside, decided, Draw.InkSoft, TextAnchor.MiddleRight);
    }

    // ---- The list ----

    private float ListHeight(float width) => decisions.Count * RowHeight + (details?.Height(width - 2f - 18f - Indent) ?? 0f);

    private void List(Rect outside, float height)
    {
        scroll = Draw.BeginScroll(outside, scroll, height);
        float width = outside.width - 18f, y = 0f;
        foreach (Decision decision in decisions)
        {
            Row(new Rect(0f, y, width, RowHeight), decision);
            y += RowHeight;
            if (decision == open)
            {
                float detailsHeight = details!.Height(width - Indent);
                details.DrawIn(new Rect(Indent, y, width - Indent, detailsHeight));
                y += detailsHeight;
            }
            Draw.Fill(new Rect(0f, y - 1f, outside.width, 1f), Draw.Line);
        }
        Draw.EndScroll();
    }

    private void Row(Rect row, Decision decision)
    {
        float x = row.xMax - 6f;
        foreach ((Choice choice, string text) in new[] { (Choice.Allow, "Warning.Allow"), (Choice.AllowOnce, "Warning.AllowOnce"), (Choice.TurnOff, "Warning.TurnOff") })
        {
            float wide = Draw.WidthOf(Texts[text]) + 24f;
            x -= wide;
            if (Draw.Option(new Rect(x, row.y + 7f, wide + 1f, 32f), Texts[text], decision.Choice == choice))
                decision.Choice = choice;
        }

        var line = new Rect(row.x, row.y, x - row.x - 12f, row.height - 1f);
        if (Draw.IsOver(line))
            Draw.Fill(line, new Color(1f, 1f, 1f, 0.05f));
        Draw.Picture(new Rect(line.x + 14f, line.center.y - 9f, 18f, 18f), decision.IsDangerous ? "Dangerous" : decision.IsChecked ? "Checked" : "WorthALook");
        Draw.Label(new Rect(line.x + Indent, line.y, NameWidth - 12f, line.height), Draw.Cut(Draw.Plain(decision.Name), NameWidth - 12f), Draw.Ink);
        var rest = new Rect(line.x + Indent + NameWidth, line.y, line.width - Indent - NameWidth, line.height);
        if (decision.IsChecked || decision.Explanation.Gained.Count > 0)
        {
            string mark = Texts[decision.IsChecked ? "Settings.Checked" : "Settings.Gained"];
            Draw.Label(rest, mark, decision.IsChecked ? Draw.Blue : Draw.Yellow);
            rest.xMin += Draw.WidthOf(mark) + 14f;
        }
        Draw.Label(rest, Draw.Cut(string.Join(" · ", decision.Description.All.Select(id => Texts[$"Rule.{id}.Short"])), rest.width), Draw.InkSoft);
        if (Draw.Clicked(line))
            Toggle(decision);
    }

    private void Toggle(Decision decision)
    {
        open = open == decision ? null : decision;
        details = open == null ? null : new ModDetails(open, amongOthers: decisions.Any(d => !d.Question.IsNewMod));
    }

    // ---- The buttons ----

    private void Footer(Rect rect)
    {
        Draw.Fill(new Rect(rect.x, rect.y, rect.width, 1f), Draw.Edge);
        var line = new Rect(rect.x + Space, rect.y + 14f, rect.width - 2f * Space, 36f);
        // A mod that was held back is off already, and only comes back with a restart.
        bool isOff = decisions.Any(d => d.Choice == Choice.TurnOff && !d.IsHeldBack), isBack = decisions.Any(d => d.Choice is Choice.Allow or Choice.AllowOnce && d.IsHeldBack);
        bool isDone = decisions.All(d => d.Choice != Choice.None);
        List<Decision> lowRisk = decisions.Where(d => d.Choice == Choice.None && !d.IsDangerous).ToList();

        string close = Texts["Warning.CloseGame"], allow = Texts["Warning.AllowLowRisk"], next = Texts[isBack ? "Restarted.WithMods" : isOff ? "Warning.Restart" : "Warning.Continue"];
        var closeButton = new Rect(line.x, line.y, Draw.WidthOf(close) + 32f, line.height);
        float nextWidth = Mathf.Max(180f, Draw.WidthOf(next) + 32f), allowWidth = Draw.WidthOf(allow) + 32f;
        var nextButton = new Rect(line.xMax - nextWidth, line.y, nextWidth, line.height);
        var allowButton = new Rect(nextButton.x - 12f - allowWidth, line.y, allowWidth, line.height);

        if (Draw.Button(closeButton, close))
            MainThread.EndGame(); // The loading thread waits for an answer until the end, so nothing is changed and no mod starts.
        var note = new Rect(closeButton.xMax + 12f, rect.y + 2f, allowButton.x - closeButton.xMax - 24f, rect.height - 4f);
        Draw.Label(note, isOff || isBack ? Texts["Warning.Backup", Startup.BackupFolder] : Texts["Warning.AllowStays"], Draw.InkSoft);
        if (Draw.Button(allowButton, allow, enabled: lowRisk.Count > 0))
            foreach (Decision decision in lowRisk)
                decision.Choice = Choice.Allow;
        if (Draw.Button(nextButton, next, main: true, enabled: isDone))
        {
            answered.Set();
            Destroy(gameObject);
        }
    }

#if SELFTEST
    public void Do(string step)
    {
        if (int.TryParse(step, out int number))
            Toggle(decisions[number]);
        else if (step == "technical")
            details?.ShowTechnical();
        else if (step == "allow")
            decisions.ForEach(d => d.Choice = Choice.Allow);
        else if (step == "once")
            decisions.ForEach(d => d.Choice = Choice.AllowOnce);
        else if (step == "off")
            decisions[0].Choice = Choice.TurnOff;
        else if (step == "go")
            answered.Set();
        else if (step == "close")
            MainThread.EndGame();
    }
#endif
}
