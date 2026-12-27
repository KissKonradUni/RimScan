using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace RimScan;

/// <summary>What a call needs and gives back.</summary>
/// <param name="Name">"Type::Method", without the parameters.</param>
/// <param name="Assembly">Where the type should come from. Empty if it is in this assembly.</param>
internal sealed record CallShape(string Type, string Name, string Assembly, IReadOnlyList<string> Parameters, bool IsInstance, bool Returns)
{
    /// <summary>With the object that it is called on.</summary>
    public int ArgumentCount => Parameters.Count + (IsInstance ? 1 : 0);
}

/// <summary>
/// Turns metadata handles into readable names. The assembly that a type should come from is left out on purpose: RimWorld's
/// runtime redirects assembly names and looks types up loosely, so that part of a reference proves nothing.
/// </summary>
/// <remarks>
/// The library has a decoder for signatures, but it calls itself without a limit. A signature with enough nested arrays would
/// overflow the stack, and no catch can stop that from ending the game.
/// </remarks>
internal sealed class Names
{
    private const int MaxDepth = 32;

    private readonly MetadataReader metadata;
    private readonly Budget budget;
    private readonly Dictionary<EntityHandle, string> types = new();
    private readonly Dictionary<int, string> texts = new();

    public Names(MetadataReader metadata, Budget budget) => (this.metadata, this.budget) = (metadata, budget);

    /// <summary>"Namespace.Outer+Inner". Generic types keep their number, as in "List`1", but not their arguments.</summary>
    public string Type(EntityHandle handle) => Type(handle, 0);

    /// <summary>"Type::Method(Parameter,Parameter)" or "Type::field". Works for own members and for those of other assemblies.</summary>
    public string Member(EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MemberReference:
                MemberReference reference = metadata.GetMemberReference((MemberReferenceHandle)handle);
                return Join(ParentName(reference.Parent), Text(reference.Name), Parameters(reference.Signature));
            case HandleKind.MethodDefinition:
                MethodDefinition method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
                return Join(Type(method.GetDeclaringType()), Text(method.Name), Parameters(method.Signature));
            case HandleKind.MethodSpecification:
                return Member(GenericMethod(handle));
            default:
                throw new BadImageFormatException($"{handle.Kind} is not a member");
        }
    }

    /// <summary>Same as Member, without the parameters. Used to say where something was found.</summary>
    public string Method(MethodDefinitionHandle handle)
    {
        MethodDefinition method = metadata.GetMethodDefinition(handle);
        return Join(Type(method.GetDeclaringType()), Text(method.Name), "");
    }

    public CallShape Call(EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
            handle = GenericMethod(handle);
        if (handle.Kind == HandleKind.MemberReference)
        {
            MemberReference reference = metadata.GetMemberReference((MemberReferenceHandle)handle);
            return Shape(ParentName(reference.Parent), Text(reference.Name), AssemblyOf(reference.Parent), reference.Signature);
        }
        if (handle.Kind != HandleKind.MethodDefinition)
            throw new BadImageFormatException($"{handle.Kind} cannot be called");
        MethodDefinition method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
        return Shape(Type(method.GetDeclaringType()), Text(method.Name), "", method.Signature);
    }

    /// <summary>For a call through a pointer, which has no name.</summary>
    public CallShape Pointer(EntityHandle handle) => Shape("", "", "", PointerSignature(handle));

    /// <summary>True if the pointer leads to machine code, and not to a C# method.</summary>
    public bool IsNativePointer(EntityHandle handle) =>
        metadata.GetBlobReader(PointerSignature(handle)).ReadSignatureHeader().CallingConvention is not (SignatureCallingConvention.Default or SignatureCallingConvention.VarArgs);

    /// <summary>A string in the code.</summary>
    public string LoadedText(int token)
    {
        if (!texts.TryGetValue(token, out string? text))
            texts[token] = text = Counted(metadata.GetUserString((UserStringHandle)MetadataTokens.Handle(token)));
        return text;
    }

    /// <summary>Counts a text that was put together somewhere else as work.</summary>
    public string Counted(string text)
    {
        budget.Spend(text.Length);
        return text;
    }

    /// <summary>"Type::field" for a field of this assembly.</summary>
    public string Field(FieldDefinitionHandle handle)
    {
        FieldDefinition field = metadata.GetFieldDefinition(handle);
        return Join(Type(field.GetDeclaringType()), Text(field.Name), "");
    }

    /// <summary>Return type first, then the parameters.</summary>
    public List<string> SignatureTypes(BlobHandle signature)
    {
        BlobReader reader = metadata.GetBlobReader(signature);
        return MethodSignature(ref reader, 0);
    }

    public string Text(StringHandle handle)
    {
        string text = metadata.GetString(handle);
        budget.Spend(text.Length);
        return text;
    }

    /// <summary>The method that a generic call like Foo&lt;int&gt;() was made from.</summary>
    public EntityHandle GenericMethod(EntityHandle handle)
    {
        EntityHandle method = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        if (method.Kind == HandleKind.MethodSpecification)
            throw new BadImageFormatException("a generic method made from another one");
        return method;
    }

    private string AssemblyOf(EntityHandle type)
    {
        // Generic and nested types are not followed. Nothing that asks for the assembly needs them.
        if (type.Kind != HandleKind.TypeReference)
            return "";
        EntityHandle scope = metadata.GetTypeReference((TypeReferenceHandle)type).ResolutionScope;
        return scope.Kind == HandleKind.AssemblyReference ? Text(metadata.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) : "";
    }

    private CallShape Shape(string type, string method, string assembly, BlobHandle signature)
    {
        List<string> found = SignatureTypes(signature);
        bool isInstance = metadata.GetBlobReader(signature).ReadSignatureHeader().IsInstance;
        return new CallShape(type, $"{type}::{method}", assembly, found.Skip(1).ToList(), isInstance, found[0] != "System.Void");
    }

    private BlobHandle PointerSignature(EntityHandle handle) => handle.Kind == HandleKind.StandaloneSignature
        ? metadata.GetStandaloneSignature((StandaloneSignatureHandle)handle).Signature
        : throw new BadImageFormatException($"{handle.Kind} is not a signature");

    private string Join(string type, string member, string parameters)
    {
        string name = $"{type}::{member}{parameters}";
        budget.Spend(name.Length);
        return name;
    }

    private string ParentName(EntityHandle parent) => parent.Kind switch
    {
        HandleKind.MethodDefinition => Type(metadata.GetMethodDefinition((MethodDefinitionHandle)parent).GetDeclaringType()),
        HandleKind.ModuleReference => Text(metadata.GetModuleReference((ModuleReferenceHandle)parent).Name),
        _ => Type(parent),
    };

    private string Parameters(BlobHandle signature)
    {
        BlobReader reader = metadata.GetBlobReader(signature);
        if (reader.ReadSignatureHeader().Kind == SignatureKind.Field)
            return "";
        reader.Reset();
        return "(" + string.Join(",", MethodSignature(ref reader, 0).Skip(1)) + ")";
    }

    private string Type(EntityHandle handle, int depth)
    {
        if (types.TryGetValue(handle, out string? known))
            return known;
        CheckDepth(depth);
        string name;
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                TypeDefinition definition = metadata.GetTypeDefinition((TypeDefinitionHandle)handle);
                TypeDefinitionHandle outer = definition.GetDeclaringType();
                name = outer.IsNil ? FullName(definition.Namespace, definition.Name) : Type(outer, depth + 1) + "+" + Text(definition.Name);
                break;
            case HandleKind.TypeReference:
                TypeReference reference = metadata.GetTypeReference((TypeReferenceHandle)handle);
                name = reference.ResolutionScope.Kind == HandleKind.TypeReference
                    ? Type(reference.ResolutionScope, depth + 1) + "+" + Text(reference.Name)
                    : FullName(reference.Namespace, reference.Name);
                break;
            case HandleKind.TypeSpecification:
                BlobReader signature = metadata.GetBlobReader(metadata.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
                name = SignatureType(ref signature, depth + 1);
                break;
            default:
                throw new BadImageFormatException($"{handle.Kind} is not a type");
        }
        budget.Spend(name.Length);
        return types[handle] = name;
    }

    private string FullName(StringHandle space, StringHandle name) => space.IsNil ? Text(name) : Text(space) + "." + Text(name);

    private List<string> MethodSignature(ref BlobReader reader, int depth)
    {
        SignatureHeader header = reader.ReadSignatureHeader();
        if (header.IsGeneric)
            reader.ReadCompressedInteger();
        int count = reader.ReadCompressedInteger();
        var found = new List<string> { SignatureType(ref reader, depth + 1) };
        for (int i = 0; i < count; i++)
            found.Add(SignatureType(ref reader, depth + 1));
        return found;
    }

    /// <summary>Reads one type of a signature. The numbers are from ECMA-335, II.23.1.16.</summary>
    private string SignatureType(ref BlobReader reader, int depth)
    {
        CheckDepth(depth);
        budget.Spend(1);
        byte code = reader.ReadByte();
        switch (code)
        {
            case 0x01: return "System.Void";
            case 0x02: return "System.Boolean";
            case 0x03: return "System.Char";
            case 0x04: return "System.SByte";
            case 0x05: return "System.Byte";
            case 0x06: return "System.Int16";
            case 0x07: return "System.UInt16";
            case 0x08: return "System.Int32";
            case 0x09: return "System.UInt32";
            case 0x0A: return "System.Int64";
            case 0x0B: return "System.UInt64";
            case 0x0C: return "System.Single";
            case 0x0D: return "System.Double";
            case 0x0E: return "System.String";
            case 0x16: return "System.TypedReference";
            case 0x18: return "System.IntPtr";
            case 0x19: return "System.UIntPtr";
            case 0x1C: return "System.Object";
            case 0x0F: return SignatureType(ref reader, depth + 1) + "*";
            case 0x10: return SignatureType(ref reader, depth + 1) + "&";
            case 0x1D: return SignatureType(ref reader, depth + 1) + "[]";
            case 0x11: // a struct
            case 0x12: // a class
                return Type(reader.ReadTypeHandle(), depth + 1);
            case 0x13: return "!" + reader.ReadCompressedInteger(); // T of a type
            case 0x1E: return "!!" + reader.ReadCompressedInteger(); // T of a method
            case 0x14:
                return Array(ref reader, depth);
            case 0x15: // a generic type with its arguments
                reader.ReadByte();
                string name = Type(reader.ReadTypeHandle(), depth + 1);
                for (int i = reader.ReadCompressedInteger(); i > 0; i--)
                    SignatureType(ref reader, depth + 1);
                return name;
            case 0x1B: // a function pointer
                MethodSignature(ref reader, depth + 1);
                return "method*";
            case 0x1F: // modifiers, such as volatile
            case 0x20:
                reader.ReadTypeHandle();
                return SignatureType(ref reader, depth + 1);
            case 0x41: // markers in front of a type
            case 0x45:
                return SignatureType(ref reader, depth + 1);
            default:
                throw new BadImageFormatException($"unknown type 0x{code:X2} in a signature");
        }
    }

    /// <summary>An array with more than one dimension.</summary>
    private string Array(ref BlobReader reader, int depth)
    {
        string item = SignatureType(ref reader, depth + 1);
        int rank = reader.ReadCompressedInteger();
        for (int sizes = reader.ReadCompressedInteger(); sizes > 0; sizes--)
            reader.ReadCompressedInteger();
        for (int bounds = reader.ReadCompressedInteger(); bounds > 0; bounds--)
            reader.ReadCompressedSignedInteger();
        return $"{item}[{new string(',', Math.Clamp(rank - 1, 0, MaxDepth))}]";
    }

    private static void CheckDepth(int depth)
    {
        if (depth > MaxDepth)
            throw new BadImageFormatException("a type is nested too deeply");
    }
}
