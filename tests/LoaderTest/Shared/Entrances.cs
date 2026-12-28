using System;
using System.Runtime.CompilerServices;
using Prepatcher;
using RimScanTest;
using Verse;

[assembly: Loud("on the assembly")]

namespace RimScanTest;

/// <summary>An attribute whose constructor is code of the mod.</summary>
[AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
internal sealed class LoudAttribute : Attribute
{
    public LoudAttribute(string where) => Journal.Write("attribute " + where);
}

/// <summary>The game creates this one itself, before it adds any field. RimScan starts here.</summary>
internal sealed class EarliestAttribute : Prepatcher.DefaultValueAttribute
{
    private static bool wasHere;

    public EarliestAttribute() : base(null)
    {
        // A stack trace can create it once more.
        if (wasHere)
            return;
        wasHere = true;
        Journal.Write("attribute of a Prepatcher field");
        Reached.Attribute();
    }
}

internal sealed class NeverCreated { }

/// <summary>All ways into a mod that are known to run before or with the first Mod constructor.</summary>
internal static class Entrances
{
    [ModuleInitializer]
    internal static void Module() => Journal.Write("module initializer");

    [PrepatcherField]
    [Earliest]
    public static extern ref bool Unused(this NeverCreated nothing);

    /// <summary>A field that Prepatcher adds to a class of the game. There are objects of this class already, and each gets its first value from Value.</summary>
    [PrepatcherField]
    [ValueInitializer(nameof(Value))]
    public static extern ref int Added(this ModContentPack mod);

    private static bool hasValue;

    public static int Value(ModContentPack mod)
    {
        // Once for each mod in the list, and the first time is enough.
        if (!hasValue)
        {
            hasValue = true;
            Journal.Write("first value of a Prepatcher field");
        }
        return 1;
    }
}

#if FREEPATCH
/// <summary>Needs Harmony. Without it, the game fails to load this, turns off all mods and starts loading again.</summary>
internal static class Patches
{
    [FreePatch]
    [Loud("on the free patch")]
    public static void Patch(Mono.Cecil.ModuleDefinition module) => Journal.Write("free patch");
}
#endif

[Loud("on the Mod class")]
internal sealed class TestMod : Mod
{
    static TestMod() => Journal.Write("static constructor of the Mod class");

    public TestMod(ModContentPack content) : base(content)
    {
        Journal.Write("Mod constructor");
        Reached.Constructor();
    }
}
