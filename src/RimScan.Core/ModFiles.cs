using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;

namespace RimScan;

/// <summary>Lists what is in a mod folder. Folders that are links are never entered, as they can lead anywhere, or in a circle.</summary>
internal static class ModFiles
{
    private static readonly EnumerationOptions everything = new()
    {
        RecurseSubdirectories = true,
        // The defaults would skip hidden files and those that cannot be opened, and both should be noticed.
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };

    /// <returns>Paths inside the mod folder, with / between folders.</returns>
    public static List<string> All(string mod) => List(mod, (ref FileSystemEntry entry) => !entry.IsDirectory);

    /// <summary>Folders that are links.</summary>
    public static List<string> LinkedFolders(string mod) => List(mod, (ref FileSystemEntry entry) => entry.IsDirectory && IsLink(ref entry));

    private static List<string> List(string mod, FileSystemEnumerable<string>.FindPredicate include) =>
        new FileSystemEnumerable<string>(mod, (ref FileSystemEntry entry) => Path.GetRelativePath(mod, entry.ToFullPath()).Replace('\\', '/'), everything)
        {
            ShouldIncludePredicate = include,
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !IsLink(ref entry),
        }.OrderBy(path => path, StringComparer.Ordinal).ToList();

    private static bool IsLink(ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;
}
