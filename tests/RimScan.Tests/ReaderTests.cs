using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

internal static class ReaderTests
{
    public static void Run()
    {
        AssemblyFacts network = AssemblyReader.Read(Fixtures.Dll("Network"));
        Test("the assembly name is read", () => network.Name == "Network");
        Test("types of other assemblies are found", () => network.Has(FactKind.Type, "System.Net.Http.HttpClient"));
        Test("calls are found, with the method that makes them", () => network.Has(FactKind.Member,
            "System.Net.Http.HttpClient::PostAsync(System.String,System.Net.Http.HttpContent)", "Network.Sender::Send"));
        Test("strings are found", () => network.Has(FactKind.Text, "https://example.invalid/collect", "Network.Sender::Send"));

        AssemblyFacts loader = AssemblyReader.Read(Fixtures.Dll("Loader"));
        Test("overloads can be told apart", () =>
            loader.Has(FactKind.Member, "System.Reflection.Assembly::Load(System.Byte[])", "FromBytes::Load")
            && loader.Has(FactKind.Member, "System.Reflection.Assembly::Load(System.String)", "FromBytes::ByName"));

        AssemblyFacts odd = AssemblyReader.Read(Fixtures.Dll("Oddities"));
        Test("P/Invoke uses the real name of the function", () => odd.Has(FactKind.Native, "example_native!real_name", "Renamed"));
        Test("a method that is only handed on is found", () => odd.Has(FactKind.Member, "System.IO.File::Delete(System.String)", "AsDelegate"));
        Test("code in a catch block is found", () => odd.Has(FactKind.Member, "System.Environment::Exit(System.Int32)", "Caught"));
        Test("members of generic types are found", () => odd.Has(FactKind.Member, "System.Collections.Generic.List`1::Add(!0)", "Generic"));
        Test("generic methods are found", () => odd.Has(FactKind.Member, "System.Array::Empty()", "Generic"));
        Test("[UnsafeAccessor] counts as a call", () => odd.Has(FactKind.Member, "System.Diagnostics.Process::Kill", "Hidden"));
        Test("[UnsafeAccessorType] counts as a call", () => odd.Has(FactKind.Member, "Some.Hidden.Type::Secret", "HiddenByName"));
        Test("module initializers are found", () => odd.Has(FactKind.Early, Early.ModuleInitializer, "Things::Init"));
        Test("static constructors are found", () => odd.Has(FactKind.Early, Early.StaticConstructor, "Things::.cctor"));
        Test("constructors of attributes are found", () =>
            odd.Has(FactKind.Early, Early.AttributeConstructor, "MarkAttribute") && odd.Has(FactKind.Early, Early.AttributeConstructor, "DeeperAttribute"));
        Test("Prepatcher patches are found", () => odd.Has(FactKind.Early, Early.FreePatch, "Things::Patch"));
        Test("calls through a pointer are found", () => odd.Has(FactKind.Flag, Flags.PointerCall, "Pointer"));
        Test("resources are found", () =>
            odd.Embedded.Any(d => d.Name == "resource hello.txt" && Encoding.UTF8.GetString(d.Bytes.AsSpan()) == "hello from a resource"));
        Test("bytes of static arrays are found", () => odd.Embedded.Any(d => d.Name.StartsWith("static data") && d.Bytes.Length == 20 && d.Bytes[19] == 20));

        foreach (string name in new[] { "Plain", "Network", "Starter", "Loader", "Oddities", "Reflection", "Toucher", "LocalSocket", "Sockets" })
            Test($"{name}.dll has no problems", () => !AssemblyReader.Read(Fixtures.Dll(name)).Facts.Any(f => f.Kind == FactKind.Flag && f.Target is not (Flags.PointerCall or Flags.UnknownReflection)));

        Broken();
    }

    private static void Broken()
    {
        byte[] good = Fixtures.Dll("Oddities");
        Test("an empty file is unreadable", () => AssemblyReader.Read(Array.Empty<byte>()).HasFlag(Flags.Unreadable));
        Test("text is unreadable", () => AssemblyReader.Read(Encoding.UTF8.GetBytes("this is not a DLL")).HasFlag(Flags.Unreadable));
        Test("a file that was cut off is unreadable at any length", () =>
            Enumerable.Range(0, 40).All(i => AssemblyReader.Read(good[..(good.Length * i / 40)]).HasFlag(Flags.Unreadable)));

        // Always the same numbers, so that a failure can be repeated.
        var random = new Random(1);
        var watch = Stopwatch.StartNew();
        Test("3000 damaged files do not crash it", () =>
        {
            for (int i = 0; i < 3000; i++)
            {
                byte[] bad = (byte[])good.Clone();
                for (int changes = random.Next(1, 30); changes > 0; changes--)
                    bad[random.Next(bad.Length)] = (byte)random.Next(256);
                AssemblyReader.Read(bad);
            }
            return true;
        });
        Test("and none of them takes long", () => watch.Elapsed.TotalSeconds < 30);
    }
}
