using System;
using System.IO;
using System.Linq;
using System.Text;

namespace RimScan;

/// <summary>
/// A quick look if a mod could run code before the first Mod constructor. RimScan cannot show anything on the screen at that point, so it
/// has no time to scan all mods. This only searches for the names of the attributes, which are always readable in a DLL that uses them.
/// A field without a first value counts as well, as a mod can put an attribute of its own on it.
/// </summary>
public static class EarlyCode
{
    private static readonly byte[][] names = new[] { "PrepatcherFieldAttribute", "ValueInitializerAttribute", "InjectedFieldAttribute", "FreePatchAttribute", "FreePatchAllAttribute" }
        .Select(Encoding.ASCII.GetBytes).ToArray();

    /// <param name="mod">Folder of the mod.</param>
    /// <param name="game">For example 1.7.</param>
    public static bool MayBeIn(string mod, Version game) => LoadFolders.Of(mod, game).Assemblies(mod).Any(HasName);

    private static bool HasName(string file)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(file);
            return names.Any(name => bytes.AsSpan().IndexOf(name) >= 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing can run from a dead link. Anything else is unknown, so the mod is scanned now, which reports the file.
            return !ModFiles.IsDeadLink(file, out _);
        }
    }
}
