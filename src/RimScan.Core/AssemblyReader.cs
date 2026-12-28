using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace RimScan;

/// <summary>
/// Reads what a DLL does, without ever loading it. The file is treated as hostile: whatever is wrong with it becomes a fact,
/// and never an exception.
/// </summary>
public sealed class AssemblyReader
{
    /// <summary>Work allowed for each byte of the file, and for any file however small.</summary>
    private const long WorkPerByte = 50, WorkForAll = 10_000_000;

    private readonly PEReader file;
    private readonly int length;
    private readonly HashSet<Fact> facts = new();
    private readonly List<EmbeddedData> embedded = new();
    private readonly Budget budget;
    private IReadOnlyDictionary<string, Tracer.Known> fields = new Dictionary<string, Tracer.Known>();
    private MetadataReader metadata = null!;
    private Names names = null!;
    private string assemblyName = "";

    private AssemblyReader(byte[] bytes)
    {
        file = new PEReader(ImmutableArray.Create(bytes));
        length = bytes.Length;
        budget = new Budget(WorkForAll + WorkPerByte * bytes.Length);
    }

    public static AssemblyFacts Read(byte[] bytes)
    {
        var reader = new AssemblyReader(bytes);
        using (reader.file)
        {
            // A broken file can make the library throw almost anything. What was found before that still counts.
            try
            {
                reader.ReadAll();
            }
            catch (Exception e)
            {
                reader.Unreadable("", e);
            }
        }
        return new AssemblyFacts(reader.assemblyName, LocalSockets.Mark(reader.facts), reader.embedded);
    }

    private void ReadAll()
    {
        // A file which is no PE at all fails here.
        if (file.PEHeaders.SectionHeaders.Any(s => (long)s.PointerToRawData + s.SizeOfRawData > length))
            Add(FactKind.Flag, Flags.Unreadable, "the end of the file is missing");
        if (!file.HasMetadata)
        {
            Add(FactKind.Flag, Flags.NativeBinary, "");
            return;
        }
        ReadHeader(file.PEHeaders.CorHeader!);
        metadata = file.GetMetadataReader();
        names = new Names(metadata, budget);
        if (metadata.IsAssembly)
            assemblyName = names.Text(metadata.GetAssemblyDefinition().Name);

        // Each part on its own: when one is broken, the others are still read.
        ForEach(metadata.TypeReferences, handle => Add(FactKind.Type, names.Type(handle), ""));
        ForEach(metadata.CustomAttributes, ReadAttribute);
        ForEach(metadata.TypeDefinitions, ReadEarlyMethods);
        fields = KnownFields();
        ForEach(metadata.MethodDefinitions, ReadMethod);
        ForEach(metadata.ManifestResources, ReadResource);
        ForEach(metadata.FieldDefinitions, ReadStaticData);
    }

    private void ReadHeader(CorHeader header)
    {
        if (header.ManagedNativeHeaderDirectory.Size != 0)
            Add(FactKind.Flag, Flags.PrecompiledCode, "");
        if ((header.Flags & CorFlags.ILOnly) == 0 || header.VtableFixupsDirectory.Size != 0)
            Add(FactKind.Flag, Flags.MixedCode, "");
    }

    // ---- Methods ----

    private void ReadMethod(MethodDefinitionHandle handle)
    {
        MethodDefinition method = metadata.GetMethodDefinition(handle);
        string where = names.Method(handle);
        try
        {
            if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0)
                ReadImport(method, where);
            if (method.RelativeVirtualAddress == 0)
                return;
            if ((method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL)
                Add(FactKind.Flag, Flags.MixedCode, where);
            else
                ReadBody(file.GetMethodBody(method.RelativeVirtualAddress), where);
        }
        catch (Exception e) when (e is not OutOfBudgetException)
        {
            Unreadable(where, e);
        }
    }

    private void ReadImport(MethodDefinition method, string where)
    {
        MethodImport import = method.GetImport();
        string library = import.Module.IsNil ? "" : names.Text(metadata.GetModuleReference(import.Module).Name);
        string entry = names.Text(import.Name.IsNil ? method.Name : import.Name);
        Add(FactKind.Native, library + "!" + entry, where);
    }

    private void ReadBody(MethodBodyBlock body, string where)
    {
        MethodCode code = CodeOf(body);
        if (!code.Complete)
            Add(FactKind.Flag, Flags.Unreadable, where);
        IReadOnlyDictionary<int, string> values = new Dictionary<int, string>();
        if (code.Overlaps)
            Add(FactKind.Flag, Flags.OverlappingCode, where); // Tracing it would give wrong answers.
        else
            ForEach(new[] { code }, _ => values = ReadTrace(code, where), where);
        ForEach(code.Instructions, instruction => ReadInstruction(instruction, values.GetValueOrDefault(instruction.Offset), where), where);
    }

    private MethodCode CodeOf(MethodBodyBlock body)
    {
        IEnumerable<int> handlers = body.ExceptionRegions.SelectMany(r =>
            r.Kind == ExceptionRegionKind.Filter ? new[] { r.HandlerOffset, r.FilterOffset } : new[] { r.HandlerOffset });
        return Instructions.Read(body.GetILBytes(), handlers, budget);
    }

    /// <summary>
    /// Fields that get their value in one place only, such as "static string folder = Path.Combine(...)". Only needed to see what is
    /// started, so it is skipped for the many DLLs that start nothing.
    /// </summary>
    private IReadOnlyDictionary<string, Tracer.Known> KnownFields()
    {
        var known = new Dictionary<string, Tracer.Known>();
        if (!facts.Contains(new Fact(FactKind.Type, "System.Diagnostics.Process", "")))
            return known;
        // One field can be made from another, so it takes a few rounds.
        for (int round = 0; round < 3; round++)
        {
            var stores = new List<(string Field, Tracer.Known? Value)>();
            foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
            {
                try
                {
                    MethodDefinition method = metadata.GetMethodDefinition(handle);
                    if (method.RelativeVirtualAddress == 0 || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL)
                        continue;
                    MethodCode code = CodeOf(file.GetMethodBody(method.RelativeVirtualAddress));
                    if (code.Overlaps || !code.Complete)
                        return new Dictionary<string, Tracer.Known>();
                    stores.AddRange(Tracer.Trace(code, names, known).Stores);
                }
                catch (Exception e) when (e is not OutOfBudgetException)
                {
                    // This method could write into any field, so none of them is known. ReadMethod reports what is wrong with it.
                    return new Dictionary<string, Tracer.Known>();
                }
            }
            Dictionary<string, Tracer.Known> next = stores.GroupBy(s => s.Field).Where(g => g.Count() == 1 && g.First().Value != null)
                .ToDictionary(g => g.Key, g => g.First().Value!);
            if (next.Count == known.Count)
                break;
            known = next;
        }
        return known;
    }

    /// <returns>The text that calls get, by the offset of the call.</returns>
    private IReadOnlyDictionary<int, string> ReadTrace(MethodCode code, string where)
    {
        Tracer.Result result = Tracer.Trace(code, names, fields);
        foreach ((FactKind kind, string target) in result.Found)
            Add(kind, target, where);
        return result.Values;
    }

    private void ReadInstruction(Instruction instruction, string? value, string where)
    {
        switch (instruction.Code.OperandType)
        {
            case OperandType.InlineString:
                Add(FactKind.Text, names.LoadedText((int)instruction.Operand), where);
                break;
            case OperandType.InlineSig:
                bool isNative = names.IsNativePointer(MetadataTokens.EntityHandle((int)instruction.Operand));
                Add(FactKind.Flag, isNative ? Flags.NativeCall : Flags.PointerCall, where);
                break;
            // Covers calls, but also ldftn and ldtoken: both can hand a method to something else that calls it.
            case OperandType.InlineMethod:
            case OperandType.InlineField:
            case OperandType.InlineTok:
                ReadUse(MetadataTokens.EntityHandle((int)instruction.Operand), value, where);
                break;
        }
    }

    private void ReadUse(EntityHandle used, string? value, string where)
    {
        if (used.Kind == HandleKind.MethodSpecification)
            used = names.GenericMethod(used);
        // The other kinds are fields of this assembly, and types, which are listed already. Only for sockets it matters who asks for the type.
        if (used.Kind == HandleKind.MemberReference)
            facts.Add(new Fact(FactKind.Member, names.Member(used), where, value));
        else if (used.Kind == HandleKind.MethodDefinition)
            Add(FactKind.OwnCall, names.Method((MethodDefinitionHandle)used), where);
        else if (used.Kind is HandleKind.TypeReference or HandleKind.TypeSpecification && names.Type(used) is var type && LocalSockets.IsSocketType(type))
            Add(FactKind.Type, type, where);
    }

    // ---- Code that runs early, and attributes ----

    private void ReadEarlyMethods(TypeDefinitionHandle handle)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        bool isAttribute = Inherits(type, parent => parent == "System.Attribute" || parent.StartsWith("Prepatcher.", StringComparison.Ordinal));
        foreach (MethodDefinitionHandle method in type.GetMethods())
        {
            string name = names.Text(metadata.GetMethodDefinition(method).Name);
            if (name == ".cctor")
                // The one of <Module> is what the compiler makes from [ModuleInitializer].
                Add(FactKind.Early, names.Type(handle) == "<Module>" ? Early.ModuleInitializer : Early.StaticConstructor, names.Method(method));
            else if (name == ".ctor" && isAttribute)
            {
                Add(FactKind.Early, Early.AttributeConstructor, names.Method(method));
                // The game creates these before it adds any field, so this is even earlier than a first value.
                if (Inherits(type, parent => parent.StartsWith("Prepatcher.", StringComparison.Ordinal)))
                    Add(FactKind.Early, Early.FieldValue, names.Method(method));
            }
        }
    }

    private bool Inherits(TypeDefinition type, Func<string, bool> isParent)
    {
        // The limit is for types that inherit from each other in a circle.
        for (int i = 0; i < 20 && !type.BaseType.IsNil; i++)
        {
            if (isParent(names.Type(type.BaseType)))
                return true;
            if (type.BaseType.Kind != HandleKind.TypeDefinition)
                return false;
            type = metadata.GetTypeDefinition((TypeDefinitionHandle)type.BaseType);
        }
        return false;
    }

    private void ReadAttribute(CustomAttributeHandle handle)
    {
        CustomAttribute attribute = metadata.GetCustomAttribute(handle);
        string name = names.Member(attribute.Constructor);
        string type = name[..name.IndexOf("::", StringComparison.Ordinal)];
        // The game's own attribute can also be on a property. Without an initializer, it runs no code of the mod.
        if (type == "Waylith.Injection.InjectedFieldAttribute" && metadata.GetBlobBytes(attribute.Value).AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes("Initializer")) >= 0)
            Add(FactKind.Early, Early.FieldValue, attribute.Parent.Kind == HandleKind.MethodDefinition ? names.Method((MethodDefinitionHandle)attribute.Parent) : "");
        if (attribute.Parent.Kind != HandleKind.MethodDefinition)
            return;
        var method = (MethodDefinitionHandle)attribute.Parent;
        switch (type)
        {
            case "Prepatcher.ValueInitializerAttribute":
                Add(FactKind.Early, Early.FieldValue, names.Method(method));
                break;
            case "System.Runtime.CompilerServices.ModuleInitializerAttribute":
                Add(FactKind.Early, Early.ModuleInitializer, names.Method(method));
                break;
            case "Prepatcher.FreePatchAttribute":
            case "Prepatcher.FreePatchAllAttribute":
                Add(FactKind.Early, Early.FreePatch, names.Method(method));
                break;
            case "System.Runtime.CompilerServices.UnsafeAccessorAttribute":
                ReadAccessor(method, metadata.GetBlobReader(attribute.Value));
                break;
        }
    }

    /// <summary>
    /// [UnsafeAccessor] turns a method into a direct call of a private member. That member becomes a fact like any other call,
    /// so that the same rules apply.
    /// </summary>
    private void ReadAccessor(MethodDefinitionHandle handle, BlobReader value)
    {
        MethodDefinition method = metadata.GetMethodDefinition(handle);
        value.ReadUInt16(); // always 1
        bool isConstructor = value.ReadInt32() == 0; // UnsafeAccessorKind.Constructor
        string member = names.Text(method.Name);
        if (value.ReadUInt16() > 0) // named arguments, of which Name is the only one
        {
            value.ReadByte(); // property or field
            value.ReadByte(); // its type
            value.ReadSerializedString();
            member = value.ReadSerializedString() ?? member;
        }

        // A constructor returns the type it belongs to. Everything else takes it as the first parameter.
        List<string> types = names.SignatureTypes(method.Signature);
        string type = isConstructor || types.Count < 2 ? types[0] : types[1];
        type = AccessorTypeName(method, isConstructor ? 0 : 1) ?? type.TrimEnd('&');
        Add(FactKind.Member, $"{type}::{(isConstructor ? ".ctor" : member)}", names.Method(handle));
    }

    /// <summary>[UnsafeAccessorType("Some.Type, Some.Assembly")] names a type that cannot be written in code.</summary>
    /// <param name="position">0 is the return value, and 1 is the first parameter.</param>
    private string? AccessorTypeName(MethodDefinition method, int position)
    {
        foreach (ParameterHandle parameter in method.GetParameters())
        {
            if (metadata.GetParameter(parameter).SequenceNumber != position)
                continue;
            foreach (CustomAttributeHandle handle in metadata.GetParameter(parameter).GetCustomAttributes())
            {
                CustomAttribute attribute = metadata.GetCustomAttribute(handle);
                if (!names.Member(attribute.Constructor).StartsWith("System.Runtime.CompilerServices.UnsafeAccessorTypeAttribute::", StringComparison.Ordinal))
                    continue;
                BlobReader value = metadata.GetBlobReader(attribute.Value);
                value.ReadUInt16();
                return value.ReadSerializedString()?.Split(',')[0].Trim();
            }
        }
        return null;
    }

    // ---- Data inside the file ----

    private void ReadResource(ManifestResourceHandle handle)
    {
        ManifestResource resource = metadata.GetManifestResource(handle);
        if (!resource.Implementation.IsNil)
            return; // It is in another file.
        BlobReader data = file.GetSectionData(file.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress).GetReader();
        data.Offset = checked((int)resource.Offset);
        int length = data.ReadInt32();
        AddData("resource " + names.Text(resource.Name), data, length);
    }

    /// <summary>The values in "new byte[] { 1, 2, 3 }" are stored as a field whose type has exactly that size.</summary>
    private void ReadStaticData(FieldDefinitionHandle handle)
    {
        FieldDefinition field = metadata.GetFieldDefinition(handle);
        if ((field.Attributes & FieldAttributes.HasFieldRVA) == 0)
            return;
        BlobReader signature = metadata.GetBlobReader(field.Signature);
        signature.ReadSignatureHeader();
        if (signature.ReadByte() != 0x11)
            return; // A single number, which is too small to hide anything.
        EntityHandle type = signature.ReadTypeHandle();
        if (type.Kind == HandleKind.TypeDefinition)
            AddData("static data " + names.Text(field.Name), file.GetSectionData(field.GetRelativeVirtualAddress()).GetReader(),
                metadata.GetTypeDefinition((TypeDefinitionHandle)type).GetLayout().Size);
    }

    private void AddData(string name, BlobReader data, int length)
    {
        if (length < 0 || length > data.RemainingBytes)
            throw new BadImageFormatException($"{name} is longer than the file");
        budget.Spend(length);
        embedded.Add(new EmbeddedData(name, ImmutableArray.Create(data.ReadBytes(length))));
    }

    // ---- Helpers ----

    /// <summary>Goes on with the next item when one of them is broken.</summary>
    private void ForEach<T>(IEnumerable<T> items, Action<T> read, string where = "")
    {
        foreach (T item in items)
        {
            try
            {
                read(item);
            }
            catch (Exception e) when (e is not OutOfBudgetException)
            {
                Unreadable(where, e);
            }
        }
    }

    private void Add(FactKind kind, string target, string where) => facts.Add(new Fact(kind, target, where));

    private void Unreadable(string where, Exception why) =>
        Add(FactKind.Flag, Flags.Unreadable, where.Length > 0 ? where : why.Message);
}
