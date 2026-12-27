using Prepatcher;
using Verse;

namespace RimScan;

/// <summary>
/// The earliest point where the game runs code of a mod: it gives a new field its first value. The field itself is not used.
/// Not a [FreePatch], as that comes later, and needs Harmony. Without Harmony, the game would fail to load it and reset the mod list.
/// </summary>
internal static class EarlyEntry
{
    private static bool wasHere;

    [PrepatcherField]
    [ValueInitializer(nameof(Start))]
    public static extern ref bool RimScanWasHere(this ModContentPack mod);

    /// <summary>The game calls this once for each mod in the list.</summary>
    public static bool Start(ModContentPack mod)
    {
        if (!wasHere)
        {
            wasHere = true;
            Startup.CheckEarlyMods();
        }
        return true;
    }
}

/// <summary>The second point. No constructor of the mods below has run yet, and the game can draw while this waits.</summary>
public sealed class RimScanMod : Mod
{
    private readonly SettingsPage page = new();

    public RimScanMod(ModContentPack content) : base(content) => Startup.CheckAllMods();

#if SELFTEST
    internal SettingsPage Page => page;
#endif

    public override string SettingsCategory() => "RimScan";

    public override void DoSettingsWindowContents(UnityEngine.Rect rect) => page.DrawIn(rect);
}
