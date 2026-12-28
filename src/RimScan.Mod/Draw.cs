using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimScan;

/// <summary>
/// Draws in the look of the game, at a time when most of the game is not there yet. There are no Defs, no sounds, no translations and no list of
/// windows. Everything in the game that asks where the mouse is needs that list, so this has buttons of its own. Widgets.ButtonText and
/// Mouse.IsOver would fail as soon as the mouse is over them.
/// </summary>
internal static class Draw
{
    public static readonly Color Ink = Color.white, InkSoft = new(0.8f, 0.8f, 0.8f), InkDim = new(0.65f, 0.65f, 0.65f);
    public static readonly Color Edge = new ColorInt(97, 108, 122).ToColor, Line = new(0.23f, 0.23f, 0.24f), Bar = new ColorInt(42, 43, 44).ToColor, Deep = new(0.045f, 0.055f, 0.065f);
    public static readonly Color Gold = new(0.75f, 0.66f, 0.47f), Selected = new(0.32f, 0.29f, 0.22f), Off = new(0.21f, 0.21f, 0.215f), OffEdge = new(0.38f, 0.38f, 0.38f);
    public static readonly Color Red = new(1f, 0.48f, 0.42f), Yellow = new(0.95f, 0.75f, 0.3f);
    /// <summary>For what we looked at. Not green, as that would say that it is safe.</summary>
    public static readonly Color Blue = new(0.62f, 0.72f, 0.84f);

    public const float ScrollBar = 18f;

    private static readonly Dictionary<string, Texture2D> pictures = new();

    /// <summary>The mouse only counts inside of this. A button that is scrolled out of sight must not be clicked. In the current coordinates.</summary>
    private static Rect? clip;

    public static void Begin()
    {
        GUI.depth = 0; // In front of the loading screen.
        Verse.UI.ApplyUIScale();
        Text.WordWrap = true;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        clip = null;
    }

    /// <summary>A window in the middle of the screen. The background of the game stays visible around it.</summary>
    public static Rect Window(float width, float height)
    {
        var rect = new Rect(Mathf.Round((Verse.UI.screenWidth - width) / 2f), Mathf.Round((Verse.UI.screenHeight - height) / 2f), width, height);
        Widgets.DrawWindowBackground(rect);
        return rect;
    }

    public static void Fill(Rect rect, Color color) => Widgets.DrawBoxSolid(rect, color);

    public static void Frame(Rect rect, Color color)
    {
        Fill(new Rect(rect.x, rect.y, rect.width, 1f), color);
        Fill(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), color);
        Fill(new Rect(rect.x, rect.y, 1f, rect.height), color);
        Fill(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), color);
    }

    public static void Label(Rect rect, string text, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool big = false)
    {
        Text.Font = big ? GameFont.Medium : GameFont.Small;
        Text.Anchor = anchor;
        GUI.color = color;
        Widgets.Label(rect, text);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
    }

    /// <summary>Two sentences in one line. Chinese and Japanese have no space between them, and the game would even start a new line there.</summary>
    public static string Join(string first, string second) => first + (second == "" || first.EndsWith('。') ? "" : " ") + second;

    public static float HeightOf(string text, float width)
    {
        Text.Font = GameFont.Small;
        return Text.CalcHeight(text, width);
    }

    public static float WidthOf(string text)
    {
        Text.Font = GameFont.Small;
        return Text.CalcSize(text).x;
    }

    /// <summary>Shortens a text to one line.</summary>
    public static string Cut(string text, float width)
    {
        if (WidthOf(text) <= width)
            return text;
        int length = text.Length;
        while (length > 0 && WidthOf(text[..length] + "...") > width)
            length--;
        return text[..length] + "...";
    }

    /// <summary>Texts from other mods. They could contain tags for colours, or letters that change how the rest looks.</summary>
    public static string Plain(string text) =>
        string.Concat(text.Where(c => c is not ('<' or '>') && char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format)));

    /// <summary>A picture from Textures/RimScan. Those of other mods are loaded by the game, but only much later.</summary>
    public static void Picture(Rect rect, string name)
    {
        if (!pictures.TryGetValue(name, out Texture2D? picture))
        {
            pictures[name] = picture = new Texture2D(2, 2);
            picture.LoadImage(File.ReadAllBytes(Path.Combine(Startup.OwnFolder, "Textures", "RimScan", name + ".png")));
        }
        GUI.DrawTexture(rect, picture);
    }

    /// <param name="main">The button that the window is about.</param>
    public static bool Button(Rect rect, string label, bool main = false, bool enabled = true)
    {
        bool isOver = enabled && IsOver(rect);
        GUI.color = enabled ? Color.white : new Color(0.55f, 0.55f, 0.55f);
        Widgets.DrawAtlas(rect, isOver && Input.GetMouseButton(0) ? Widgets.ButtonBGAtlasClick : Widgets.ButtonBGAtlas);
        GUI.color = Color.white;
        if (isOver)
            Fill(rect.ContractedBy(1f), new Color(1f, 1f, 1f, 0.08f));
        if (main && enabled)
            Frame(rect, Gold);
        Label(rect, label, enabled ? Ink : InkDim, TextAnchor.MiddleCenter);
        return enabled && Clicked(rect);
    }

    /// <summary>One of a few choices next to each other.</summary>
    public static bool Option(Rect rect, string label, bool isSelected)
    {
        Fill(rect, isSelected ? Selected : IsOver(rect) ? OffEdge : Off);
        Frame(rect, isSelected ? Gold : OffEdge);
        Label(rect, label, isSelected ? Ink : InkSoft, TextAnchor.MiddleCenter);
        return Clicked(rect);
    }

    /// <summary>A text that can be clicked.</summary>
    public static bool Link(Rect rect, string label)
    {
        Color color = IsOver(rect) ? Ink : InkSoft;
        Label(rect, label, color);
        Fill(new Rect(rect.x, rect.center.y + 9f, WidthOf(label), 1f), color);
        return Clicked(rect);
    }

    public static bool Clicked(Rect rect) => (clip == null || clip.Value.Contains(Event.current.mousePosition)) && GUI.Button(rect, "", GUIStyle.none);

    public static bool IsOver(Rect rect) => rect.Contains(Event.current.mousePosition) && (clip == null || clip.Value.Contains(Event.current.mousePosition));

    /// <returns>The new position. Everything until EndScroll is drawn inside of it, from 0.</returns>
    public static Vector2 BeginScroll(Rect outside, Vector2 position, float height)
    {
        position = GUI.BeginScrollView(outside, position, new Rect(0f, 0f, outside.width - ScrollBar, height));
        clip = new Rect(position.x, position.y, outside.width, outside.height);
        return position;
    }

    public static void EndScroll()
    {
        GUI.EndScrollView();
        clip = null;
    }
}
