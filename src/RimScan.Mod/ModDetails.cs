using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>Explains one mod below its line in a list: what it can do, our comment, that of the author, and the technical details.</summary>
internal sealed class ModDetails
{
    private const float Space = 18f, Bullet = 16f, TechnicalLine = 22f;
    private const int MaxNames = 5, MaxPlaces = 4;

    /// <param name="IsBullet">One of a list of things.</param>
    private sealed record Line(string Text, Color Color, bool IsBullet = false);

    private readonly List<Line> lines;
    private readonly List<string> technical;
    private bool showTechnical;

    private static Texts Texts => Startup.Texts;

    /// <param name="amongOthers">There are also mods that the player knows already, so it is worth telling that this one is new.</param>
    /// <param name="shown">A text that the player sees right above, so it is not repeated.</param>
    public ModDetails(Decision mod, bool amongOthers, string shown = "")
    {
        lines = Describe(mod, amongOthers, shown != "").Where(line => line.IsBullet || line.Text != shown).ToList();
        technical = mod.Question.Report.Findings.Where(f => mod.Description.All.Contains(f.Id) || mod.Description.All.Any() == false)
            .SelectMany(f => f.Evidence.Take(MaxPlaces).Select(e => Draw.Plain($"{f.Id}: {e.File}: {e.Fact.Where} | {e.Fact.Target}{(e.Fact.Value == null ? "" : $" \"{e.Fact.Value}\"")}"))).ToList();
    }

    public void ShowTechnical() => showTechnical = true;

    private static IEnumerable<Line> Describe(Decision mod, bool amongOthers, bool hasReason)
    {
        Description description = mod.Description;
        if (mod.IsChecked)
            yield return new Line(mod.Explanation.IsSameVersion ? Texts["Details.Checked"] : Texts["Details.CheckedBefore", mod.Explanation.Review!.Date], Draw.Blue);
        else if (mod.IsKnownDanger)
        {
            // The reason in the simple view is the same in fewer words.
            if (!hasReason)
                yield return new Line(Texts["Details.KnownDanger"], Draw.Blue);
        }
        else if (mod.Question.Report.Tier >= Tier.Suspicious)
            yield return new Line(Texts[mod.IsDangerous ? "Details.Dangerous" : "Details.WorthALook"], mod.IsDangerous ? Draw.Red : Draw.Yellow);
        else
            yield return new Line(Texts["Settings.NothingHarmful"], Draw.InkSoft);

        // The text above asks the player to read it, so it cannot be below a long list.
        bool isLookedAt = mod.Explanation.IsLookedAt;
        if (isLookedAt)
            foreach (Line line in OurComment(mod))
                yield return line;

        if (description.New.Count > 0)
            yield return new Line(Texts["Details.NewAbilities"], Draw.Ink);
        else if (mod.Question.IsUpdate)
            yield return new Line(Texts[mod.Question.NewAbilities.Count == 0 ? "Details.UpdatedSame" : "Details.Updated"], Draw.Ink);
        else if (mod.Question.IsStricter)
            yield return new Line(Texts["Details.Stricter"], Draw.Ink);
        else if (mod.Question.IsNewMod && amongOthers)
            yield return new Line(Texts["Details.NewMod"], Draw.Ink);
        foreach (string id in description.All)
            yield return new Line(Texts[$"Rule.{id}.Long"], Draw.Ink, IsBullet: true);

        foreach ((string id, bool isConnected) in description.Together)
            yield return new Line(Draw.Join(Texts["Details.Together", Texts[$"Rule.{id}.Long"]], isConnected ? "" : Texts["Details.NotConnected"]), Draw.Ink);

        if (mod.NeededBy.Count > 0)
            yield return new Line(Texts["Warning.NeedsMod", Names(mod.NeededBy)], Draw.Ink);
        if (!isLookedAt)
            foreach (Line line in OurComment(mod))
                yield return line;
        foreach (AuthorNote author in mod.Explanation.AuthorNotes)
            yield return new Line(Draw.Join(Texts["Details.AuthorComment", Draw.Plain(author.Text)], Texts["Details.AuthorUnchecked"]), Draw.InkSoft);
    }

    private static IEnumerable<Line> OurComment(Decision mod)
    {
        if (mod.Explanation.Review is not { } review)
            yield break;
        string note = "Note." + review.PackageId, comment = Texts["Details.OurComment", Texts.Has(note) ? Texts[note] : review.Text];
        // Combos have no short name. They are made of abilities, so there is nearly always one with a name.
        List<string> gained = mod.Explanation.Gained.Where(id => Texts.Has($"Rule.{id}.Short")).Select(id => Texts[$"Rule.{id}.Short"]).ToList();
        if (gained.Count > 0)
            yield return new Line(Texts["Details.Gained", review.Date, string.Join(" · ", gained)], Draw.Yellow);
        else if (!mod.Explanation.IsLookedAt || (mod.IsKnownDanger && !mod.Explanation.IsSameVersion))
            comment = Draw.Join(mod.Explanation.IsSameVersion ? Texts["Details.SameVersion"] : Texts["Details.OtherVersion", review.Date], comment);
        yield return new Line(comment, mod.Explanation.IsLookedAt ? Draw.Ink : Draw.InkSoft);
    }

    /// <summary>Harmony is needed by nearly everything, so only the first few are named.</summary>
    private static string Names(IReadOnlyList<string> mods)
    {
        string names = Draw.Plain(string.Join(", ", mods.Take(MaxNames)));
        return mods.Count > MaxNames ? $"{names} {Texts["Details.AndMore", mods.Count - MaxNames]}" : names;
    }

    public float Height(float width) => lines.Sum(line => HeightOf(line, width) + 6f) + 28f + (showTechnical ? technical.Count * TechnicalLine + 20f : 0f) + 10f;

    private static float HeightOf(Line line, float width) => Draw.HeightOf(line.Text, width - Space - (line.IsBullet ? Bullet : 0f));

    public void DrawIn(Rect rect)
    {
        float y = rect.y;
        foreach (Line line in lines)
        {
            float height = HeightOf(line, rect.width), indent = line.IsBullet ? Bullet : 0f;
            if (line.IsBullet)
                Draw.Fill(new Rect(rect.x + 3f, y + 9f, 4f, 4f), line.Color);
            Draw.Label(new Rect(rect.x + indent, y, rect.width - Space - indent, height), line.Text, line.Color, TextAnchor.UpperLeft);
            y += height + 6f;
        }
        string label = Texts[showTechnical ? "Details.HideTechnical" : "Details.ShowTechnical"];
        bool isClicked = Draw.Link(new Rect(rect.x, y, Draw.WidthOf(label), 24f), label);
        y += 28f;
        if (showTechnical)
        {
            var box = new Rect(rect.x, y, rect.width - Space, technical.Count * TechnicalLine + 12f);
            Draw.Fill(box, Draw.Deep);
            Draw.Frame(box, Draw.OffEdge);
            for (int i = 0; i < technical.Count; i++)
                Draw.Label(new Rect(box.x + 10f, box.y + 6f + i * TechnicalLine, box.width - 20f, TechnicalLine), Draw.Cut(technical[i], box.width - 20f), Draw.InkSoft);
        }
        if (isClicked)
            showTechnical = !showTechnical;
    }
}
