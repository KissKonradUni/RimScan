using System;
using System.IO;
using System.Linq;

namespace RimScan.Tests;

internal static class Fixtures
{
    /// <summary>The bytes of a DLL that was built from tests/Fixtures.</summary>
    public static byte[] Dll(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".dll"));

    public static bool Has(this AssemblyFacts assembly, FactKind kind, string target, string where = "") =>
        assembly.Facts.Any(f => f.Kind == kind && f.Target == target && f.Where.Contains(where));

    public static bool HasFlag(this AssemblyFacts assembly, string flag) => assembly.Has(FactKind.Flag, flag);
}

/// <summary>A mod folder that is deleted at the end of the test.</summary>
internal sealed class FakeMod : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("rimscan-test-").FullName;

    public FakeMod() => With("About/About.xml", "<ModMetaData />");

    public FakeMod With(string path, string text) => With(path, System.Text.Encoding.UTF8.GetBytes(text));

    public FakeMod With(string path, byte[] bytes)
    {
        string full = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return this;
    }

    public FakeMod WithDll(string path, string fixture) => With(path, Fixtures.Dll(fixture));

    /// <param name="target">From the folder of the link. It does not have to be there.</param>
    public FakeMod WithLink(string path, string target)
    {
        string full = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.Delete(full);
        // Windows writes the target into the link as it is, and does not find it with the other kind of slash.
        File.CreateSymbolicLink(full, target.Replace('/', Path.DirectorySeparatorChar));
        return this;
    }

    public void Dispose() => Directory.Delete(Folder, recursive: true);
}
