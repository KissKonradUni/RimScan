using Prepatcher;
using Verse;

namespace RimScan;

/// <summary>
/// The earliest point where the game runs code of a mod: it looks for fields that mods want to add to its classes, and creates the
/// attributes that describe them. This is before any field is added, so also before the first values of other mods.
/// Not a [FreePatch], as that comes later, and needs Harmony. Without Harmony, the game would fail to load it and reset the mod list.
/// </summary>
internal sealed class CheckFirstAttribute : Prepatcher.DefaultValueAttribute
{
    public CheckFirstAttribute() : base(null) => Startup.CheckEarlyMods();
}

internal static class EarlyEntry
{
    /// <summary>
    /// There is never an object of this class, and that matters: the game adds the fields of all mods together, and on macOS it cannot add
    /// any to objects that exist already. If one field fails, those of all other mods fail with it.
    /// </summary>
    internal sealed class NeverCreated { }

    /// <summary>Only there to carry the attribute.</summary>
    [PrepatcherField]
    [CheckFirst]
    public static extern ref bool Unused(this NeverCreated nothing);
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
