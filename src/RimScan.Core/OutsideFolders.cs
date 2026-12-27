using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;

namespace RimScan;

/// <summary>
/// Finds ways to load code from outside of the mod folder, where it is not scanned.
/// </summary>
internal static class OutsideFolders
{
    public static IReadOnlyList<Fact> Find(string mod) => FromLinks(mod).Concat(FromLoadFolders(mod)).ToList();

    /// <summary>Folders that are links. The scanner does not enter them, but the game does.</summary>
    private static IEnumerable<Fact> FromLinks(string mod) =>
        ModFiles.LinkedFolders(mod).Select(folder => Outside(folder + " is a link"));

    /// <summary>The game puts these paths together with Path.Combine, which also takes "../OtherMod" and "/home/someone".</summary>
    private static IEnumerable<Fact> FromLoadFolders(string mod)
    {
        try
        {
            // The version and conditions like IfModActive are ignored: it is odd in any case.
            return LoadFolders.Listed(mod).Where(l => Leaves(mod, l.Path)).Select(l => Outside("LoadFolders.xml: " + l.Path)).Distinct().ToList();
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            // The game may be less strict and still read it.
            return new[] { new Fact(FactKind.Flag, Flags.Unreadable, "LoadFolders.xml: " + e.Message) };
        }
    }

    private static bool Leaves(string mod, string folder)
    {
        folder = folder.Replace('\\', '/');
        if (folder == "/")
            return false; // The game takes this as the mod folder itself.
        // A colon is a drive on Windows. It is checked on every system, so that all of them find the same.
        if (folder.StartsWith('/') || folder.Contains(':'))
            return true;
        string inside = Path.GetRelativePath(mod, Path.Combine(mod, folder)).Replace('\\', '/');
        return inside == ".." || inside.StartsWith("../", StringComparison.Ordinal);
    }

    private static Fact Outside(string what) => new(FactKind.Flag, Flags.OutsideFolder, what);
}
