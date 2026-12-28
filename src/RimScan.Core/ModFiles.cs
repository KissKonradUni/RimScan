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
        // The defaults would skip hidden files and those that cannot be opened, and both should be noticed.
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };

    /// <returns>Paths inside the mod folder, with / between folders. A link to a folder that is not there counts as a file.</returns>
    public static List<string> All(string mod) => List(mod).Where(entry => entry.Kind == Kind.File).Select(entry => entry.Path).ToList();

    /// <summary>Folders that are links.</summary>
    public static List<string> LinkedFolders(string mod) => List(mod).Where(entry => entry.Kind == Kind.LinkedFolder).Select(entry => entry.Path).ToList();

    /// <summary>Folders that cannot be opened, so nobody knows what is in them.</summary>
    public static List<string> ClosedFolders(string mod) => List(mod).Where(entry => entry.Kind == Kind.ClosedFolder).Select(entry => entry.Path).ToList();

    /// <summary>True if the file is a link that leads nowhere, or in a circle.</summary>
    /// <param name="target">What the link says.</param>
    public static bool IsDeadLink(string file, out string target)
    {
        target = "";
        try
        {
            var link = new FileInfo(file);
            if (link.LinkTarget == null)
                return false;
            target = link.LinkTarget;
            return link.ResolveLinkTarget(returnFinalTarget: true) is not { } end || !(File.Exists(end.FullName) || Directory.Exists(end.FullName));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A circle ends up here. Without a target, not even the link could be read.
            return e is IOException && target != "";
        }
    }

    private enum Kind { File, Folder, LinkedFolder, ClosedFolder }

    private static List<(string Path, Kind Kind)> List(string mod)
    {
        var found = new List<(string Path, Kind Kind)>();
        var open = new Stack<string>(new[] { mod });
        while (open.TryPop(out string? folder))
        {
            try
            {
                List<(string Path, Kind Kind)> inside = new FileSystemEnumerable<(string, Kind)>(folder, (ref FileSystemEntry entry) =>
                    (entry.ToFullPath(), !entry.IsDirectory ? Kind.File : IsLink(ref entry) ? Kind.LinkedFolder : Kind.Folder), everything).ToList();
                found.AddRange(inside);
                foreach ((string path, _) in inside.Where(entry => entry.Kind == Kind.Folder))
                    open.Push(path);
            }
            catch (Exception e) when (folder != mod && e is (IOException or UnauthorizedAccessException))
            {
                found.Add((folder, Kind.ClosedFolder));
            }
        }
        return found.Select(entry => (Path: Path.GetRelativePath(mod, entry.Path).Replace('\\', '/'), entry.Kind)).OrderBy(entry => entry.Path, StringComparer.Ordinal).ToList();
    }

    private static bool IsLink(ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;
}
