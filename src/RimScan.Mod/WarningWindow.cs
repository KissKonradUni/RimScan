using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>
/// Asks what should happen to the mods that can do something unusual. Loading waits until everything is decided. At first it only shows what
/// needs a decision, with one reason and two buttons for each mod. "Show details" adds everything else, and RimScan remembers that choice.
/// </summary>
internal sealed class WarningWindow : MonoBehaviour
{
    private const float SimpleWidth = 760f, DetailedWidth = 1100f, FooterHeight = 64f, RowHeight = 46f, FoldHeight = 40f, Space = 18f, Indent = 48f, NameWidth = 250f;

    private readonly ManualResetEventSlim answered = new();
    private List<Decision> decisions = new();
    private IReadOnlyList<string> above = Array.Empty<string>();
    private Decision? open;
    private ModDetails? details;
    private Vector2 scroll;
    private bool isFolded = true;

    private static Texts Texts => Startup.Texts;

    private static bool IsSimple => !Startup.ShowDetails;

    private IEnumerable<Decision> Needed => decisions.Where(d => !d.IsSettled);

    private List<Decision> Settled => decisions.Where(d => d.IsSettled).ToList();

    public void Open(List<Decision> mods, IReadOnlyList<string> modsAbove)
    {
        (decisions, above) = (mods, modsAbove);
        // A single mod has nothing to compare with, so its details are open from the start.
        if (mods.Count == 1 && !IsSimple)
            Toggle(mods[0]);
    }

    /// <summary>For the thread that loads the mods.</summary>
    public void WaitForAnswer() => answered.Wait();

    public void OnGUI()
    {
        if (answered.IsSet)
            return;
        Draw.Begin();
        float width = Mathf.Min(IsSimple ? SimpleWidth : DetailedWidth, Verse.UI.screenWidth - 40f);
        float header = HeaderHeight(width - 2f), content = ListHeight(width - 2f - Draw.ScrollBar), note = NoteHeight(width - 2f);
        float height = Mathf.Min(header + content + note + FooterHeight, Verse.UI.screenHeight - 60f);
        Rect window = Draw.Window(width, height);
        Header(new Rect(window.x + 1f, window.y + 1f, width - 2f, header - 1f));
        List(new Rect(window.x + 1f, window.y + header, width - 2f, height - header - note - FooterHeight), content);
        if (note > 0f)
            Draw.Label(new Rect(window.x + Space, window.yMax - FooterHeight - note + 8f, width - 2f * Space, note - 8f), Note(), Draw.InkSoft, TextAnchor.UpperLeft);
        Footer(new Rect(window.x + 1f, window.yMax - FooterHeight, width - 2f, FooterHeight - 1f));
#if SELFTEST
        TestPilot.Fly(this);
#endif
    }

    // ---- The header ----

    private string Title()
    {
        if (decisions.Any(d => d.IsHeldBack))
            return Texts["Restarted.Title"];
        return IsSimple ? Texts["Simple.Title", Needed.Count()] : Texts[decisions.Any(d => d.Question.IsUpdate) ? "Warning.TitleChanged" : "Warning.Title"];
    }

    private string About()
    {
        List<string> heldBack = decisions.Where(d => d.IsHeldBack).Select(d => Draw.Plain(d.Name)).ToList();
        if (heldBack.Count > 0)
            return Texts["Restarted.About", string.Join(", ", heldBack)];
        // If something can start before RimScan, "none of these has started yet" may not be true.
        if (above.Count > 0)
            return Texts["Warning.NotFirst", Draw.Plain(string.Join(", ", above))];
        return IsSimple ? Texts["Simple.About"] : Texts[decisions.Any(d => d.Question.IsUpdate) ? "Warning.AboutChanged" : "Warning.About"];
    }

    private string Decided() => Texts["Warning.Decided", decisions.Count(d => d.Choice != Choice.None), decisions.Count];

    private float AboutWidth(float width) => width - 2f * Space - (IsSimple ? 0f : Draw.WidthOf(Decided()) + 20f);

    private float HeaderHeight(float width) => 38f + Draw.HeightOf(About(), AboutWidth(width)) + 14f;

    private void Header(Rect rect)
    {
        Draw.Fill(rect, Draw.Bar);
        Draw.Fill(new Rect(rect.x, rect.yMax, rect.width, 1f), Draw.Edge);
        var inside = new Rect(rect.x + Space, rect.y + 10f, rect.width - 2f * Space, rect.height - 16f);
        Draw.Label(new Rect(inside.x, inside.y, inside.width, 30f), Title(), Draw.Ink, big: true);
        bool isWarning = above.Count > 0 && !decisions.Any(d => d.IsHeldBack);
        Draw.Label(new Rect(inside.x, inside.y + 28f, AboutWidth(rect.width), inside.height - 28f), About(), isWarning ? Draw.Yellow : Draw.InkSoft, TextAnchor.UpperLeft);
        if (!IsSimple)
            Draw.Label(inside, Decided(), Draw.InkSoft, TextAnchor.MiddleRight);
    }

    // ---- The list ----

    private float ListHeight(float width)
    {
        float rows = IsSimple
            ? Needed.Sum(d => SimpleHeight(d, width)) + (Settled.Count == 0 ? 0f : FoldHeight + (isFolded ? 0f : Settled.Count * RowHeight))
            : decisions.Count * RowHeight;
        return rows + (details?.Height(width - Indent) ?? 0f);
    }

    private void List(Rect outside, float height)
    {
        scroll = Draw.BeginScroll(outside, scroll, height);
        float width = outside.width - Draw.ScrollBar, y = 0f;
        if (IsSimple)
        {
            foreach (Decision decision in Needed.ToList())
            {
                float rowHeight = SimpleHeight(decision, width);
                SimpleRow(new Rect(0f, y, width, rowHeight), decision);
                y = Under(y + rowHeight, width, outside.width, decision);
            }
            List<Decision> settled = Settled;
            if (settled.Count > 0)
            {
                Fold(new Rect(0f, y, width, FoldHeight), settled.Count);
                y += FoldHeight;
            }
            if (!isFolded)
                foreach (Decision decision in settled)
                {
                    Row(new Rect(0f, y, width, RowHeight), decision);
                    y = Under(y + RowHeight, width, outside.width, decision);
                }
        }
        else
        {
            foreach (Decision decision in decisions)
            {
                Row(new Rect(0f, y, width, RowHeight), decision);
                y = Under(y + RowHeight, width, outside.width, decision);
            }
        }
        Draw.EndScroll();
    }

    /// <summary>The details, if they are open, and the line below a mod.</summary>
    /// <returns>Where the next one starts.</returns>
    private float Under(float y, float width, float fullWidth, Decision decision)
    {
        if (decision == open)
        {
            float height = details!.Height(width - Indent);
            details.DrawIn(new Rect(Indent, y, width - Indent, height));
            y += height;
        }
        Draw.Fill(new Rect(0f, y - 1f, fullWidth, 1f), Draw.Line);
        return y;
    }

    /// <summary>"Allow this time" is only for those who want to see everything, and where it was chosen already.</summary>
    private static List<(Choice Choice, string Text)> Choices(Decision decision, bool isSimple)
    {
        var choices = new List<(Choice, string)> { (Choice.TurnOff, Texts["Warning.TurnOff"]), (Choice.AllowOnce, Texts["Warning.AllowOnce"]), (Choice.Allow, Texts["Warning.Allow"]) };
        if (isSimple && decision.Choice != Choice.AllowOnce)
            choices.RemoveAt(1);
        return choices;
    }

    private static float ButtonWidth(string text, bool isSimple) => Draw.WidthOf(text) + (isSimple ? 32f : 24f);

    /// <returns>Where the first button starts.</returns>
    private static float Buttons(Rect row, Decision decision, bool isSimple)
    {
        float x = row.xMax - (isSimple ? 12f : 6f), height = isSimple ? 34f : 32f;
        foreach ((Choice choice, string text) in Enumerable.Reverse(Choices(decision, isSimple)))
        {
            float wide = ButtonWidth(text, isSimple);
            x -= wide;
            if (Draw.Option(new Rect(x, row.center.y - height / 2f, wide + 1f, height), text, decision.Choice == choice))
                decision.Choice = choice;
        }
        return x;
    }

    /// <summary>One sentence about why the player is asked, and its colour.</summary>
    private static (string Text, Color Color) Reason(Decision decision)
    {
        List<string> added = decision.Added.Select(id => Texts[$"Rule.{id}.Short"]).ToList();
        if (added.Count > 0)
            return (Texts["Simple.New", string.Join(" · ", added)], decision.IsDangerous ? Draw.Red : Draw.Yellow);
        if (decision.IsKnownDanger)
            return (Texts["Simple.KnownDanger"], Draw.Blue);
        if (decision.IsChecked)
            return (Texts["Settings.Checked"], Draw.Blue); // The player wanted to be asked anyway.
        if (decision.IsDangerous)
            return (Texts["Details.Dangerous"], Draw.Red);
        if (decision.Question.IsStricter)
            return (Texts["Details.Stricter"], Draw.InkSoft);
        string? worst = decision.Description.All.FirstOrDefault();
        string reason = worst == null ? Texts["Details.WorthALook"] : Texts[$"Rule.{worst}.Long"];
        return (decision.Explanation.Review == null ? Draw.Join(reason, Texts["Simple.NotLookedAt"]) : reason, Draw.InkSoft);
    }

    private static float TextWidth(Decision decision, float width) => width - Indent - 24f - Choices(decision, isSimple: true).Sum(c => ButtonWidth(c.Text, isSimple: true));

    private static float SimpleHeight(Decision decision, float width) => Mathf.Max(60f, 12f + 24f + Draw.HeightOf(Reason(decision).Text, TextWidth(decision, width)) + 12f);

    private void SimpleRow(Rect row, Decision decision)
    {
        Buttons(row, decision, isSimple: true);
        float textWidth = TextWidth(decision, row.width);
        var line = new Rect(row.x, row.y, Indent + textWidth, row.height - 1f);
        if (Draw.IsOver(line))
            Draw.Fill(line, new Color(1f, 1f, 1f, 0.05f));
        Draw.Picture(new Rect(line.x + 13f, line.center.y - 12f, 24f, 24f), decision.Picture);
        Draw.Label(new Rect(line.x + Indent, line.y + 12f, textWidth, 22f), Draw.Cut(Draw.Plain(decision.Name), textWidth), Draw.Ink);
        (string text, Color color) = Reason(decision);
        Draw.Label(new Rect(line.x + Indent, line.y + 36f, textWidth, line.height - 40f), text, color, TextAnchor.UpperLeft);
        if (Draw.Clicked(line))
            Toggle(decision);
    }

    /// <summary>One line instead of all the mods that need nothing.</summary>
    private void Fold(Rect row, int count)
    {
        string text = Texts["Simple.Others", count], link = Texts[isFolded ? "Simple.ShowThem" : "Simple.HideThem"];
        Draw.Picture(new Rect(row.x + 16f, row.center.y - 9f, 18f, 18f), "Checked");
        Draw.Label(new Rect(row.x + Indent, row.y, row.width - Indent, row.height), text, Draw.InkSoft);
        if (Draw.Link(new Rect(row.x + Indent + Draw.WidthOf(text) + 14f, row.y, Draw.WidthOf(link), row.height), link))
        {
            isFolded = !isFolded;
            if (isFolded && open is { IsSettled: true })
                Toggle(open);
        }
        Draw.Fill(new Rect(0f, row.yMax - 1f, row.width + Draw.ScrollBar, 1f), Draw.Line);
    }

    private void Row(Rect row, Decision decision)
    {
        float x = Buttons(row, decision, isSimple: false), nameWidth = IsSimple ? 170f : NameWidth;
        var line = new Rect(row.x, row.y, x - row.x - 12f, row.height - 1f);
        if (Draw.IsOver(line))
            Draw.Fill(line, new Color(1f, 1f, 1f, 0.05f));
        float size = decision.IsKnownDanger ? 22f : 18f;
        Draw.Picture(new Rect(line.x + 25f - size / 2f, line.center.y - size / 2f, size, size), decision.Picture);
        Draw.Label(new Rect(line.x + Indent, line.y, nameWidth - 12f, line.height), Draw.Cut(Draw.Plain(decision.Name), nameWidth - 12f), Draw.Ink);
        var rest = new Rect(line.x + Indent + nameWidth, line.y, line.width - Indent - nameWidth, line.height);
        (string? mark, Color color) = decision.Added.Any() ? ("Settings.Gained", Draw.Yellow) : decision.IsKnownDanger ? ("Settings.KnownDanger", Draw.Blue) : decision.IsChecked ? ("Settings.Checked", Draw.Blue) : (null, Draw.Ink);
        if (mark != null)
        {
            Draw.Label(rest, Texts[mark], color);
            rest.xMin += Draw.WidthOf(Texts[mark]) + 14f;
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

    // A mod that was held back is off already, and only comes back with a restart.
    private bool TurnsOff => decisions.Any(d => d.Choice == Choice.TurnOff && !d.IsHeldBack);

    private bool BringsBack => decisions.Any(d => d.Choice is Choice.Allow or Choice.AllowOnce && d.IsHeldBack);

    private string Note() => TurnsOff || BringsBack ? Texts["Warning.Backup", Startup.BackupFolder] : Texts["Warning.AllowStays"];

    /// <summary>In the simple window, there is no place for it between the buttons.</summary>
    private float NoteHeight(float width) => IsSimple && (TurnsOff || BringsBack) ? Draw.HeightOf(Note(), width - 2f * Space) + 16f : 0f;

    private void Footer(Rect rect)
    {
        Draw.Fill(new Rect(rect.x, rect.y, rect.width, 1f), Draw.Edge);
        var line = new Rect(rect.x + Space, rect.y + 14f, rect.width - 2f * Space, 36f);
        bool isDone = decisions.All(d => d.Choice != Choice.None);

        string close = Texts["Warning.CloseGame"], view = Texts[IsSimple ? "Warning.ShowDetails" : "Warning.ShowLess"];
        string next = Texts[BringsBack ? "Restarted.WithMods" : TurnsOff ? "Warning.Restart" : "Warning.Continue"];
        var closeButton = new Rect(line.x, line.y, Draw.WidthOf(close) + 32f, line.height);
        var viewLink = new Rect(closeButton.xMax + 16f, line.y, Draw.WidthOf(view), line.height);
        float nextWidth = Mathf.Max(180f, Draw.WidthOf(next) + 32f);
        var nextButton = new Rect(line.xMax - nextWidth, line.y, nextWidth, line.height);

        if (Draw.Button(closeButton, close))
            MainThread.EndGame(); // The loading thread waits for an answer until the end, so nothing is changed and no mod starts.
        if (Draw.Link(viewLink, view))
            SwitchView();
        if (!IsSimple)
        {
            List<Decision> lowRisk = decisions.Where(d => d.Choice == Choice.None && !d.IsDangerous).ToList();
            string allow = Texts["Warning.AllowLowRisk"];
            float allowWidth = Draw.WidthOf(allow) + 32f;
            var allowButton = new Rect(nextButton.x - 12f - allowWidth, line.y, allowWidth, line.height);
            Draw.Label(new Rect(viewLink.xMax + 16f, rect.y + 2f, allowButton.x - viewLink.xMax - 28f, rect.height - 4f), Note(), Draw.InkSoft);
            if (Draw.Button(allowButton, allow, enabled: lowRisk.Count > 0))
                foreach (Decision decision in lowRisk)
                    decision.Choice = Choice.Allow;
        }
        if (Draw.Button(nextButton, next, main: true, enabled: isDone))
        {
            answered.Set();
            Destroy(gameObject);
        }
    }

    private void SwitchView()
    {
        Startup.ShowDetails = IsSimple;
        (open, details, scroll) = (null, null, Vector2.zero);
    }

#if SELFTEST
    public void Do(string step)
    {
        if (int.TryParse(step, out int number))
            Toggle(decisions[number]);
        else if (step == "view")
            SwitchView();
        else if (step == "fold")
            isFolded = !isFolded;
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
