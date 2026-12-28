using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace RimScan;

/// <summary>
/// Follows constant texts and types through one method, to see what reflection looks for and which programs are started. It walks
/// over the instructions once and keeps track of what would be on the stack. Whatever it is not sure about is unknown.
/// </summary>
internal sealed class Tracer
{
    /// <summary>How a path in one of the game's own folders starts in the results. No text in a mod can fake this.</summary>
    public const string GameFolder = "{game folder}";

    /// <summary>A text that is known before the game runs.</summary>
    /// <param name="InGameFolder">It is a path, and starts in one of the game's own folders. The text is only what comes after that.</param>
    public sealed record Known(string Text, bool InGameFolder);

    /// <summary>Something on the stack. An unknown value has neither a text nor a type.</summary>
    private sealed class Value
    {
        public Known? Known { get; private set; }
        public string? Text => Known is { InGameFolder: false } ? Known.Text : null;
        public string? Type { get; init; }
        public int? Number { get; init; }
        /// <summary>For ProcessStartInfo.</summary>
        public bool HasArguments { get; set; }
        private bool changed;

        public Value(Known? known = null) => Known = known;

        /// <summary>For ProcessStartInfo, which gets its text later. After a second change it is unclear which one counts.</summary>
        public void Change(Known? known)
        {
            Known = changed || Known != null ? null : known;
            changed = true;
        }
    }

    /// <summary>The first text that these get is worth knowing. For all others it would only be noise.</summary>
    private static readonly HashSet<string> interesting = new()
    {
        "System.Diagnostics.Process", "System.Diagnostics.ProcessStartInfo", "System.Reflection.Assembly", "UnityEngine.Application",
    };

    private static readonly HashSet<string> typeLookups = new()
    {
        "System.Type::GetType", "System.Reflection.Assembly::GetType", "System.Reflection.Module::GetType",
        "HarmonyLib.AccessTools::TypeByName", "Verse.GenTypes::GetTypeInAnyAssembly",
    };

    /// <summary>Methods that find a member by its name, and what the runtime calls such a member.</summary>
    private static readonly Dictionary<string, string[]> memberLookups = MemberLookups();

    private readonly Names names;
    private readonly MethodCode code;
    private readonly HashSet<int> stableLocals;
    private readonly Dictionary<int, Value> locals = new();
    private readonly List<Value> stack = new();
    private readonly List<(FactKind Kind, string Target)> found = new();
    private readonly Dictionary<int, string> values = new();
    private readonly IReadOnlyDictionary<string, Known> fields;
    private readonly List<(string Field, Known? Value)> stores = new();

    private Tracer(MethodCode code, Names names, IReadOnlyDictionary<string, Known> fields)
    {
        (this.code, this.names, this.fields) = (code, names, fields);
        // A variable that is set in two places can hold either value, and one whose address is taken can change at any time.
        stableLocals = code.Instructions.Select(i => LocalOf(i)).Where(l => l.Use is LocalUse.Set or LocalUse.Address).GroupBy(l => l.Index)
            .Where(g => g.Count() == 1 && g.First().Use == LocalUse.Set).Select(g => g.Key).ToHashSet();
    }

    /// <param name="Found">Types and members that reflection looks for.</param>
    /// <param name="Values">The text that a call gets, by the offset of the call.</param>
    /// <param name="Stores">What is written into fields of this assembly. Null if it is not known.</param>
    public sealed record Result(
        IReadOnlyList<(FactKind Kind, string Target)> Found, IReadOnlyDictionary<int, string> Values, IReadOnlyList<(string Field, Known? Value)> Stores);

    /// <param name="fields">Fields whose value is known.</param>
    public static Result Trace(MethodCode code, Names names, IReadOnlyDictionary<string, Known> fields)
    {
        var tracer = new Tracer(code, names, fields);
        foreach (Instruction instruction in code.Instructions)
            tracer.Step(instruction);
        return new Result(tracer.found, tracer.values, tracer.stores);
    }

    private void Step(Instruction instruction)
    {
        // The code can also come here from somewhere else, with other values.
        if (code.JumpTargets.Contains(instruction.Offset))
            stack.Clear();

        (LocalUse use, int local) = LocalOf(instruction);
        OpCode op = instruction.Code;
        if (op.OperandType == OperandType.InlineString)
            stack.Add(new Value(new Known(names.LoadedText((int)instruction.Operand), false)));
        else if (op == OpCodes.Ldc_I4_1 || op == OpCodes.Ldc_I4_S || op == OpCodes.Ldc_I4)
            stack.Add(new Value { Number = op == OpCodes.Ldc_I4_1 ? 1 : (int)instruction.Operand });
        else if (op == OpCodes.Ldtoken)
            stack.Add(Token(MetadataTokens.EntityHandle((int)instruction.Operand)));
        else if (op.OperandType == OperandType.InlineField)
            Field(op, MetadataTokens.EntityHandle((int)instruction.Operand));
        else if (op == OpCodes.Dup)
        {
            Value top = Pop();
            stack.Add(top);
            stack.Add(top);
        }
        else if (use == LocalUse.Set)
            locals[local] = Pop();
        else if (use == LocalUse.Get)
            stack.Add(stableLocals.Contains(local) && locals.TryGetValue(local, out Value? value) ? value : new Value());
        else if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj)
            Call(instruction, op == OpCodes.Newobj);
        else if (op == OpCodes.Calli)
        {
            CallShape shape = names.Pointer(MetadataTokens.EntityHandle((int)instruction.Operand));
            Pop(shape.ArgumentCount + 1);
            if (shape.Returns)
                stack.Add(new Value());
        }
        else
        {
            Pop(Pops(op.StackBehaviourPop));
            for (int i = Pushes(op.StackBehaviourPush); i > 0; i--)
                stack.Add(new Value());
        }

        // What comes next is not reached from here.
        if (op.FlowControl is FlowControl.Branch or FlowControl.Return or FlowControl.Throw)
            stack.Clear();
    }

    private void Field(OpCode op, EntityHandle handle)
    {
        string? name = handle.Kind == HandleKind.FieldDefinition ? names.Field((FieldDefinitionHandle)handle) : null;
        bool isStore = op == OpCodes.Stfld || op == OpCodes.Stsfld;
        Known? stored = isStore ? Pop().Known : null;
        if (op == OpCodes.Stfld || op == OpCodes.Ldfld || op == OpCodes.Ldflda)
            Pop(); // the object
        // Whoever gets the address of a field can write anything into it.
        if (name != null && (isStore || op == OpCodes.Ldflda || op == OpCodes.Ldsflda))
            stores.Add((name, stored));
        if (!isStore)
            stack.Add(new Value(name != null && (op == OpCodes.Ldfld || op == OpCodes.Ldsfld) ? fields.GetValueOrDefault(name) : null));
    }

    // ---- Calls ----

    private void Call(Instruction instruction, bool isNew)
    {
        CallShape shape = names.Call(MetadataTokens.EntityHandle((int)instruction.Operand));
        Value[] arguments = Pop(isNew ? shape.ArgumentCount - 1 : shape.ArgumentCount);

        // A mod can have a class of its own called System.String or Verse.GenFilePaths, which does something else.
        bool isGenuine = genuine.Contains(shape.Assembly);
        Value? result = shape.Name switch
        {
            "System.Diagnostics.ProcessStartInfo::.ctor" => new Value(arguments.FirstOrDefault()?.Known) { HasArguments = arguments.Length > 1 },
            "System.Type::GetTypeFromHandle" => arguments.FirstOrDefault(),
            "System.String::Concat" when isGenuine && shape.Parameters.All(p => p == "System.String") => new Value(Joined(arguments)),
            "System.Activator::CreateInstance" or "System.Type::GetConstructor" => FindConstructor(arguments),
            _ when typeLookups.Contains(shape.Name) => FindType(shape, arguments),
            _ => new Value(isGenuine ? PathOf(shape, arguments) : null),
        };
        if (shape.Name == "System.Diagnostics.ProcessStartInfo::set_FileName" && arguments.Length == 2)
            arguments[0].Change(arguments[1].Known);
        else if (shape.Name is "System.Diagnostics.ProcessStartInfo::set_Arguments" or "System.Diagnostics.ProcessStartInfo::get_ArgumentList")
            arguments[0].HasArguments = true;
        else if (memberLookups.TryGetValue(shape.Name, out string[]? prefixes))
            FindMember(shape, arguments, prefixes);

        // Only the first one that was written in the brackets. With any other, Process.Start(hidden, "https://...") would look harmless.
        int first = shape.IsInstance && !isNew ? 1 : 0;
        if (interesting.Contains(shape.Type) && arguments.Length > first && Shown(arguments[first], shape.Parameters.Count > 1) is { } text)
            values[instruction.Offset] = names.Counted(text);
        if (isNew && shape.Name == LocalSockets.Constructor && shape.Parameters.Count == 3 && arguments[0].Number == LocalSockets.UnixFamily)
            values[instruction.Offset] = LocalSockets.Local;
        if (isNew || shape.Returns)
            stack.Add(result ?? new Value());
    }

    /// <param name="hasMore">The call has more than one argument.</param>
    private static string? Shown(Value value, bool hasMore)
    {
        if (value.Known is not { } known)
            return null;
        // Opening a folder needs no arguments. With some, it is a program after all.
        if (known.InGameFolder)
            return hasMore || value.HasArguments ? null : GameFolder + known.Text;
        return known.Text.Contains(GameFolder) ? null : known.Text;
    }

    // ---- Paths ----

    /// <summary>
    /// The assemblies that the used parts of .NET and the game are in. The game has them loaded before any mod, so a DLL in a mod with one
    /// of these names does not replace them.
    /// </summary>
    private static readonly HashSet<string> genuine = new()
    {
        "mscorlib", "netstandard", "System.Private.CoreLib", "System.Runtime", "System.Runtime.Extensions", "System.IO.FileSystem",
        "Assembly-CSharp", "UnityEngine", "UnityEngine.CoreModule", "UnityStubs",
    };

    /// <summary>Folders of the game, its settings and its mods. The folder for temporary files is not one of them, as anything could be in there.</summary>
    private static readonly HashSet<string> gameFolders = new()
    {
        "Verse.GenFilePaths::get_SaveDataFolderPath", "Verse.GenFilePaths::get_ConfigFolderPath", "Verse.GenFilePaths::get_SavedGamesFolderPath",
        "Verse.GenFilePaths::get_ScreenshotFolderPath", "Verse.GenFilePaths::get_DevOutputFolderPath", "Verse.GenFilePaths::get_ModsFolderPath",
        "Verse.ModContentPack::get_RootDir", "Verse.ModMetaData::get_RootDir",
        "UnityEngine.Application::get_persistentDataPath", "UnityEngine.Application::get_dataPath",
    };

    private static Known? PathOf(CallShape shape, Value[] arguments)
    {
        if (gameFolders.Contains(shape.Name))
            return new Known("", true);
        switch (shape.Name)
        {
            case "System.IO.Path::Combine" when shape.Parameters.All(p => p == "System.String"):
                // Path.Combine forgets everything in front of a full path, such as /bin/sh.
                bool isFull = arguments.Skip(1).Any(a => a.Text == null || a.Text.StartsWith('/') || a.Text.StartsWith('\\') || a.Text.Contains(':'));
                return isFull ? null : Joined(arguments.SelectMany((a, i) => i == 0 ? new[] { a } : new[] { new Value(new Known("/", false)), a }).ToArray());
            // These only change what kind of object it is.
            case "System.IO.DirectoryInfo::.ctor":
            case "System.IO.DirectoryInfo::get_FullName":
            case "System.IO.FileSystemInfo::get_FullName":
            case "System.IO.Path::GetFullPath" when arguments.Length == 1:
                return arguments.FirstOrDefault()?.Known;
            default:
                return null;
        }
    }

    /// <returns>Null if one of them is not known.</returns>
    private static Known? Joined(Value[] parts)
    {
        if (parts.Length == 0 || parts[0].Known is not { } start || parts.Skip(1).Any(p => p.Text == null))
            return null;
        return start with { Text = start.Text + string.Concat(parts.Skip(1).Select(p => p.Text)) };
    }

    // ---- Reflection ----

    private Value FindConstructor(Value[] arguments)
    {
        if (arguments.FirstOrDefault()?.Type is { } created)
            found.Add((FactKind.Member, created + "::.ctor"));
        return new Value();
    }

    private Value FindType(CallShape shape, Value[] arguments)
    {
        int position = shape.IsInstance ? 1 : 0;
        // Object.GetType() has no parameters, and gives the type of something that is there already.
        if (shape.Parameters.Count == 0)
            return new Value();
        if (arguments[position].Text is not { } text)
        {
            found.Add((FactKind.Flag, Flags.UnknownReflection));
            return new Value();
        }
        string type = WithoutAssembly(text);
        found.Add((FactKind.Type, names.Counted(type)));
        return new Value { Type = type };
    }

    /// <summary>All of them take the type first and the name second. AccessTools also takes both in one text, as "Some.Type:Member".</summary>
    private void FindMember(CallShape shape, Value[] arguments, string[] prefixes)
    {
        if (arguments.Length == 0)
            return;
        string? type = arguments[0].Type, member;
        if (!shape.IsInstance && shape.Parameters[0] == "System.String")
        {
            string[]? parts = arguments[0].Text?.Split(':');
            (type, member) = parts?.Length == 2 ? (parts[0], parts[1]) : (null, null);
        }
        else if (arguments.Length > 1 && shape.Parameters[shape.IsInstance ? 0 : 1] == "System.String")
            member = arguments[1].Text;
        else
            return; // An overload that does not look for a name.

        if (member == null)
            found.Add((FactKind.Flag, Flags.UnknownReflection));
        else if (type != null)
            found.AddRange(prefixes.Select(prefix => (FactKind.Member, names.Counted($"{type}::{prefix}{member}"))));
    }

    private Value Token(EntityHandle handle) =>
        handle.Kind is HandleKind.TypeReference or HandleKind.TypeDefinition or HandleKind.TypeSpecification
            ? new Value { Type = names.Type(handle) } : new Value();

    private static string WithoutAssembly(string type) => type.Split(',')[0].Trim();

    private static Dictionary<string, string[]> MemberLookups()
    {
        string[] same = { "" }, get = { "get_" }, set = { "set_" }, both = { "get_", "set_" };
        var lookups = new Dictionary<string, string[]>();
        foreach (string name in new[] { "GetMethod", "GetField", "GetMember", "InvokeMember" })
            lookups["System.Type::" + name] = same;
        lookups["System.Type::GetProperty"] = both;
        foreach (string start in new[] { "HarmonyLib.AccessTools::", "HarmonyLib.AccessTools::Declared" })
        {
            lookups[start + "Method"] = lookups[start + "Field"] = same;
            lookups[start + "Property"] = both;
            lookups[start + "PropertyGetter"] = get;
            lookups[start + "PropertySetter"] = set;
        }
        return lookups;
    }

    // ---- The stack ----

    /// <summary>What is missing on the stack was there before a jump, and is unknown.</summary>
    private Value Pop()
    {
        if (stack.Count == 0)
            return new Value();
        Value top = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return top;
    }

    /// <returns>In the order in which they were put there.</returns>
    private Value[] Pop(int count)
    {
        var popped = new Value[count];
        for (int i = count - 1; i >= 0; i--)
            popped[i] = Pop();
        return popped;
    }

    private static int Pops(StackBehaviour behaviour) => behaviour switch
    {
        StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
        StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4
            or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
        StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_pop1 or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8
            or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
        _ => 0,
    };

    private static int Pushes(StackBehaviour behaviour) => behaviour is StackBehaviour.Push0 or StackBehaviour.Varpush ? 0 : 1;

    // ---- Local variables ----

    private enum LocalUse { None, Get, Set, Address }

    private static (LocalUse Use, int Index) LocalOf(Instruction instruction)
    {
        int code = instruction.Code.Value & 0xFFFF;
        return code switch
        {
            >= 0x06 and <= 0x09 => (LocalUse.Get, code - 0x06), // ldloc.0 to ldloc.3
            >= 0x0A and <= 0x0D => (LocalUse.Set, code - 0x0A), // stloc.0 to stloc.3
            0x11 => (LocalUse.Get, (byte)instruction.Operand), // the short forms
            0x12 => (LocalUse.Address, (byte)instruction.Operand),
            0x13 => (LocalUse.Set, (byte)instruction.Operand),
            0xFE0C => (LocalUse.Get, (ushort)instruction.Operand), // the long forms
            0xFE0D => (LocalUse.Address, (ushort)instruction.Operand),
            0xFE0E => (LocalUse.Set, (ushort)instruction.Operand),
            _ => (LocalUse.None, 0),
        };
    }
}
