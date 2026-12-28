using System.Collections.Generic;
using System.Collections.Immutable;

namespace RimScan;

public enum FactKind
{
    /// <summary>Code uses a member of another assembly: "System.IO.File::Delete(System.String)".</summary>
    Member,
    /// <summary>The assembly refers to a type of another assembly: "System.Net.Http.HttpClient".</summary>
    Type,
    /// <summary>A P/Invoke declaration: "kernel32.dll!CreateProcessW".</summary>
    Native,
    /// <summary>A string that code loads.</summary>
    Text,
    /// <summary>A method that can run early or on its own. One of the names in <see cref="Early"/>.</summary>
    Early,
    /// <summary>Code uses a method of the same assembly. No rule can ask for these. They show which methods belong together.</summary>
    OwnCall,
    /// <summary>Something odd about the file itself. One of the names in <see cref="Flags"/>.</summary>
    Flag,
}

/// <summary>One thing that a DLL does or contains. Facts carry no opinion: the rules decide which of them matter.</summary>
/// <param name="Where">The method it was found in, or empty if it belongs to the whole file.</param>
/// <param name="Value">The text that a call gets, such as what Process.Start starts. Null if it is not known.</param>
public sealed record Fact(FactKind Kind, string Target, string Where, string? Value = null);

/// <summary>Data inside a DLL: a resource, or the first values of a static array.</summary>
public sealed record EmbeddedData(string Name, ImmutableArray<byte> Bytes);

/// <summary>Everything that was read from one DLL.</summary>
public sealed record AssemblyFacts(string Name, IReadOnlyCollection<Fact> Facts, IReadOnlyList<EmbeddedData> Embedded);

public static class Early
{
    public const string ModuleInitializer = "module-initializer";
    public const string StaticConstructor = "static-constructor";
    public const string AttributeConstructor = "attribute-constructor";
    /// <summary>A Prepatcher patch. RimWorld 1.7 runs these itself, before the first Mod constructor.</summary>
    public const string FreePatch = "free-patch";

    /// <summary>Gives a field that Prepatcher or the game adds to a class its first value, or describes it with an attribute of its own. This is the earliest of all.</summary>
    public const string FieldValue = "field-value";

    public static readonly IReadOnlyList<string> All = new[] { ModuleInitializer, StaticConstructor, AttributeConstructor, FreePatch, FieldValue };
}

public static class Flags
{
    /// <summary>The file, or one method in it, could not be read. Never means that it is fine.</summary>
    public const string Unreadable = "unreadable";
    /// <summary>A link to a file that is not there. The game cannot load it either.</summary>
    public const string DeadLink = "dead-link";
    /// <summary>A program or library without any .NET code. Nothing more is known about it.</summary>
    public const string NativeBinary = "native-binary";
    /// <summary>ReadyToRun code next to the IL. The two can differ, and the scanner only sees the IL.</summary>
    public const string PrecompiledCode = "precompiled-code";
    /// <summary>Not marked as IL only, or a method whose body is machine code.</summary>
    public const string MixedCode = "mixed-code";
    /// <summary>A jump into the middle of another instruction, which hides code from tools that read from top to bottom.</summary>
    public const string OverlappingCode = "overlapping-code";
    /// <summary>A call through a pointer to a C# method. Some mods use it to be faster.</summary>
    public const string PointerCall = "pointer-call";
    /// <summary>A call through a pointer to machine code.</summary>
    public const string NativeCall = "native-call";
    /// <summary>Reflection that looks for a name which is not written in the same method.</summary>
    public const string UnknownReflection = "unknown-reflection";
    /// <summary>A script, such as .bat or .sh.</summary>
    public const string Script = "script";
    /// <summary>A program that is named like something else, such as Chair.png.</summary>
    public const string MisleadingName = "misleading-name";

    /// <summary>The mod makes the game load a folder from outside of the mod, which is not scanned.</summary>
    public const string OutsideFolder = "outside-folder";
    /// <summary>The mod knows about RimScan, for example to patch it or to be loaded before it.</summary>
    public const string TouchesRimScan = "touches-rimscan";

    public static readonly IReadOnlyList<string> All = new[]
    {
        Unreadable, DeadLink, NativeBinary, PrecompiledCode, MixedCode, OverlappingCode, PointerCall, NativeCall, UnknownReflection, Script, MisleadingName, OutsideFolder,
        TouchesRimScan,
    };
}
