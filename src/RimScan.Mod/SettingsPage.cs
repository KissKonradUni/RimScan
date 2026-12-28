using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>Lists all mods that were checked, with what was found and what the player decided. In the mod settings of the game.</summary>
internal sealed class SettingsPage
{
    private const float RowHeight = 40f, HeadHeight = 30f, ScrollBar = 18f, Indent = 40f;

    private static readonly Tier[][] filters = { new[] { Tier.Critical, Tier.Suspicious }, new[] { Tier.Notable }, new[] { Tier.Clean } };
    private static readonly string[] filterTexts = { "Settings.Flagged", "Settings.Notable", "Settings.Clean" };

    private int filter;
    private string search = "";
    private Vector2 scroll;
    private Decision? open;
    private ModDetails? details;

    private static Texts Texts => Startup.Texts;

    public void DrawIn(Rect rect)
    {
        // Without a check, because of RIMSCAN_SKIP, there are not even texts.
        if (Startup.Texts == null)
        {
            Widgets.Label(rect, "RimScan did not check your mods this time, because the environment variable RIMSCAN_SKIP is set.");
            return;
        }
        Top(new Rect(rect.x, rect.y, rect.width, 32f));
        List<Decision> mods = Startup.Checked.Where(m => filters[filter].Contains(m.Question.Report.Tier) && Fits(m))
            .OrderByDescending(m => m.Question.Report.Tier).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        List(new Rect(rect.x, rect.y + 42f, rect.width, rect.height - 42f - 44f), mods);
        Bottom(new Rect(rect.x, rect.yMax - 34f, rect.width, 32f));
    }

    private bool Fits(Decision mod) =>
        search == "" || mod.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || mod.PackageId.Contains(search, StringComparison.OrdinalIgnoreCase);

    private void Top(Rect rect)
    {
        float x = rect.x;
        for (int i = 0; i < filters.Length; i++)
        {
            string text = Texts[filterTexts[i], Startup.Checked.Count(m => filters[i].Contains(m.Question.Report.Tier))];
            float width = Draw.WidthOf(text) + 28f;
            if (Draw.Option(new Rect(x, rect.y, width, rect.height), text, filter == i))
                (filter, open, details, scroll) = (i, null, null, Vector2.zero);
            x += width + 6f;
        }
        var field = new Rect(rect.xMax - 200f, rect.y + 1f, 200f, 30f);
        search = Widgets.TextField(field, search);
        Draw.Label(new Rect(x, rect.y, field.x - x - 8f, rect.height), Texts["Settings.Search"], Draw.InkSoft, TextAnchor.MiddleRight);
    }

    private void List(Rect rect, List<Decision> mods)
    {
        float width = rect.width - ScrollBar;
        float[] columns = { 0f, width * 0.36f, width * 0.55f, width * 0.84f, width };
        var head = new Rect(rect.x, rect.y, rect.width, HeadHeight);
        Draw.Fill(head, Draw.Bar);
        string[] titles = { "Settings.Mod", "Settings.OurView", "Settings.Why", "Settings.YouDecided" };
        for (int i = 0; i < titles.Length; i++)
            Draw.Label(new Rect(head.x + columns[i] + (i == 0 ? Indent : 0f), head.y, columns[i + 1] - columns[i] - 8f, head.height), Texts[titles[i]], Draw.InkSoft);

        var list = new Rect(rect.x, head.yMax, rect.width, rect.height - HeadHeight);
        float detailsHeight = open != null && mods.Contains(open) ? details!.Height(width - Indent) + 44f : 0f;
        scroll = Draw.BeginScroll(list, scroll, mods.Count * RowHeight + detailsHeight);
        float y = 0f;
        foreach (Decision mod in mods)
        {
            // Hundreds of lines, of which only a few can be seen.
            if (y + RowHeight + detailsHeight > scroll.y && y < scroll.y + list.height)
                Row(new Rect(0f, y, width, RowHeight), columns, mod);
            y += RowHeight;
            if (mod == open)
            {
                details!.DrawIn(new Rect(Indent, y + 8f, width - Indent, detailsHeight - 44f));
                Buttons(new Rect(Indent, y + detailsHeight - 40f, width - Indent - 18f, 30f), mod);
                y += detailsHeight;
            }
            Draw.Fill(new Rect(0f, y - 1f, width, 1f), Draw.Line);
        }
        Draw.EndScroll();
        Draw.Frame(rect, Draw.OffEdge);
    }

    private void Row(Rect row, float[] columns, Decision mod)
    {
        Tier tier = mod.Question.Report.Tier;
        if (mod == open)
            Draw.Fill(row, Draw.Selected);
        else if (Draw.IsOver(row))
            Draw.Fill(row, new Color(1f, 1f, 1f, 0.05f));
        void Cell(int column, string text, Color color, float indent = 0f)
        {
            float width = columns[column + 1] - columns[column] - 8f - indent;
            Draw.Label(new Rect(row.x + columns[column] + indent, row.y, width, row.height), Draw.Cut(text, width), color);
        }

        if (tier >= Tier.Suspicious)
            Draw.Picture(new Rect(row.x + 11f, row.center.y - 9f, 18f, 18f), mod.IsDangerous ? "Dangerous" : mod.IsChecked ? "Checked" : "WorthALook");
        Cell(0, Draw.Plain(mod.Name), Draw.Ink, Indent);
        if (tier >= Tier.Suspicious)
            Cell(1, Texts[mod.IsDangerous ? "Settings.Dangerous" : mod.IsChecked ? "Settings.Checked" : "Settings.WorthALook"], mod.IsDangerous ? Draw.Red : mod.IsChecked ? Draw.Green : Draw.Yellow);
        IEnumerable<string> why = mod.Description.All.Any() ? mod.Description.All : mod.Question.Report.Findings.Select(f => f.Id);
        Cell(2, string.Join(" · ", why.Where(id => Texts.Has($"Rule.{id}.Short")).Select(id => Texts[$"Rule.{id}.Short"])), Draw.InkSoft);
        if (tier >= Tier.Suspicious && mod.Choice is Choice.Allow or Choice.AllowOnce)
            Cell(3, Texts[mod.Choice == Choice.Allow ? "Settings.Allowed" : "Settings.AllowedOnce"], Draw.InkSoft);
        if (Draw.Clicked(row))
        {
            open = open == mod ? null : mod;
            details = open == null ? null : new ModDetails(open, amongOthers: false);
        }
    }

    private static void Buttons(Rect rect, Decision mod)
    {
        string folder = Texts["Settings.OpenModFolder"], again = Texts["Settings.AskAgain"];
        float width = Draw.WidthOf(folder) + 28f;
        if (Draw.Button(new Rect(rect.xMax - width, rect.y, width, rect.height), folder))
            Application.OpenURL(mod.Folder);
        if (mod.Question.Report.Tier < Tier.Suspicious || mod.Choice != Choice.Allow)
            return;
        float againWidth = Draw.WidthOf(again) + 28f;
        if (Draw.Button(new Rect(rect.xMax - width - 8f - againWidth, rect.y, againWidth, rect.height), again))
            Startup.Forget(mod);
    }

    private static void Bottom(Rect rect)
    {
        string lists = Texts["Settings.OldLists"], first = Texts[Startup.IsFirst ? "Settings.First" : "Settings.NotFirst"];
        float width = Draw.WidthOf(lists) + 28f;
        if (Draw.Button(new Rect(rect.x, rect.y, width, rect.height), lists))
        {
            Directory.CreateDirectory(Startup.BackupFolder);
            Application.OpenURL(Startup.BackupFolder);
        }
        Draw.Label(new Rect(rect.x + width + 12f, rect.y, rect.width - width - 12f, rect.height), first, Startup.IsFirst ? Draw.InkSoft : Draw.Yellow);
    }

#if SELFTEST
    public void Do(string step)
    {
        if (step.StartsWith("filter", StringComparison.Ordinal))
            filter = int.Parse(step["filter".Length..]);
        else if (int.TryParse(step, out int number))
            details = new ModDetails(open = Startup.Checked[number], amongOthers: false);
        else if (step == "forget")
            Startup.Forget(open!);
    }
#endif
}
