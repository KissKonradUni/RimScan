using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;

namespace RimScan;

/// <summary>
/// Knows which files of a mod cannot run in this version of the game, so that old versions and build leftovers do not count.
/// Follows Verse.ModContentPack.InitLoadFolders and Verse.ModLoadFolders of RimWorld 1.7.5041.
/// </summary>
internal sealed class LoadFolders
{
    /// <summary>What building a mod leaves behind.</summary>
    private static readonly HashSet<string> leftovers = new(StringComparer.OrdinalIgnoreCase) { "Source", "obj" };

    /// <summary>Goes into links, as the game does. What cannot be opened is left out here, and found by ModFiles.</summary>
    private static readonly EnumerationOptions gameFiles = new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true };

    private readonly List<string> active, inactive;
    private readonly HashSet<string> replaced;

    /// <param name="mod">Folder of the mod.</param>
    /// <param name="active">Folders that the game loads, the most important one first. Empty for the mod folder itself.</param>
    /// <param name="inactive">Folders for other versions of the game.</param>
    private LoadFolders(string mod, IReadOnlyList<Folder> active, IEnumerable<string> inactive)
    {
        this.active = active.Select(f => Normal(f.Path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        replaced = Replaced(mod, active);
        // If the mod folder itself is not loaded, then the DLLs directly in it are for an old version as well.
        this.inactive = inactive.Append(this.active.Contains("") ? "" : "Assemblies").Select(Normal).Where(f => f != "").Except(this.active, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <param name="Version">"1.7" or "default".</param>
    /// <param name="IsConditional">It depends on the other mods in the list.</param>
    public sealed record Folder(string Version, string Path, bool IsConditional);

    public static LoadFolders Of(string mod, Version game)
    {
        List<Folder> listed;
        try
        {
            listed = Listed(mod);
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            // The game may still be able to read it, so nothing is left out.
            return new LoadFolders(mod, Always(""), Array.Empty<string>());
        }

        List<(Version Version, string Folder)> versions = Directory.GetDirectories(mod).Select(d => Path.GetFileName(d))
            .Select(name => (Version: ParseVersion(name), Folder: name)).Where(v => v.Version != null).Select(v => (v.Version!, v.Folder)).ToList();
        // The game does not take "v1.0" for a version, but that is what it is.
        IEnumerable<string> all = Directory.GetDirectories(mod).Select(d => Path.GetFileName(d)).Where(name => ParseVersion(name.TrimStart('v', 'V')) != null)
            .Concat(listed.Select(l => l.Path));

        // The newest entry that is not too new. The game sorts them as text, not as numbers.
        string? entry = listed.Select(l => l.Version).Where(v => ParseVersion(v) is { } version && version <= game).OrderByDescending(v => v, StringComparer.Ordinal).FirstOrDefault()
            ?? listed.Select(l => l.Version).FirstOrDefault(v => v == "default");
        if (entry != null)
            // Folders with a condition count, as other mods can change at any time. The last one in the file is the most important.
            return new LoadFolders(mod, listed.Where(l => l.Version == entry).Reverse().ToList(), all);

        // Without a list: this version or the newest older one. If there are only newer ones, the oldest of them.
        List<(Version Version, string Folder)> usable = versions.Where(v => v.Version <= game).ToList();
        string? own = usable.Count > 0 ? usable.MaxBy(v => v.Version).Folder : versions.OrderBy(v => v.Version).Select(v => v.Folder).FirstOrDefault();
        return new LoadFolders(mod, own == null ? Always("Common", "") : Always(own, "Common", ""), all);
    }

    private static List<Folder> Always(params string[] paths) => paths.Select(path => new Folder("", path, false)).ToList();

    /// <summary>All folders in LoadFolders.xml.</summary>
    /// <exception cref="XmlException">It is broken.</exception>
    /// <exception cref="InvalidDataException">It is far too large.</exception>
    public static List<Folder> Listed(string mod)
    {
        var found = new List<Folder>();
        foreach (string file in Directory.EnumerateFiles(mod).Where(f => Path.GetFileName(f).Equals("LoadFolders.xml", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (XmlElement version in SafeXml.Load(file).DocumentElement!.ChildNodes.OfType<XmlElement>())
            {
                string name = version.Name.ToLowerInvariant();
                found.AddRange(version.ChildNodes.OfType<XmlElement>()
                    .Select(folder => new Folder(name.StartsWith('v') ? name[1..] : name, folder.InnerText, folder.HasAttributes)));
            }
        }
        return found;
    }

    /// <summary>
    /// If two folders both have an Assemblies/A.dll, the game only loads the one from the more important folder. A folder with a condition
    /// may not be there, so it does not replace anything.
    /// </summary>
    private static HashSet<string> Replaced(string mod, IReadOnlyList<Folder> active)
    {
        var found = new HashSet<string>();
        var taken = new HashSet<string>();
        foreach (Folder folder in active)
        {
            string path = Normal(folder.Path), assemblies = Path.Combine(mod, path, "Assemblies");
            // Folders outside of the mod are not looked into. They are a finding themselves.
            if (path.Split('/').Contains("..") || !Directory.Exists(assemblies) || new DirectoryInfo(assemblies).LinkTarget != null)
                continue;
            foreach (string file in ModFiles.All(assemblies))
            {
                if (taken.Contains(file))
                    found.Add($"{path}Assemblies/{file}");
                else if (!folder.IsConditional)
                    taken.Add(file);
            }
        }
        return found;
    }

    /// <summary>
    /// True for files that only another version of the game would load, and for build leftovers. Files in unusual places are not among
    /// them: some mods load DLLs from folders of their own, even from those of other mods.
    /// </summary>
    /// <param name="path">Inside the mod folder, with / between folders.</param>
    public bool CannotRun(string path)
    {
        if (replaced.Contains(path))
            return true;
        if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && active.Any(folder => IsIn(path, folder + "Assemblies/")))
            return false;
        string[] folders = path.Split('/')[..^1];
        if (folders.Any(leftovers.Contains))
            return true;
        // The innermost folder decides: with "1.6/Core" active, it does not matter that "1.6" is not.
        int LongestIn(List<string> list) => list.Where(folder => IsIn(path, folder)).Select(folder => folder.Length).DefaultIfEmpty(-1).Max();
        return LongestIn(inactive) > LongestIn(active);
    }

    /// <summary>Full paths of the DLLs that the game loads by itself. Also those that another one replaces, to be on the safe side.</summary>
    public IEnumerable<string> Assemblies(string mod) => active.Select(folder => Path.Combine(mod, folder, "Assemblies")).Where(Directory.Exists)
        .SelectMany(folder => Directory.GetFiles(folder, "*", gameFiles)).Where(file => file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));

    private static bool IsIn(string path, string folder) => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

    /// <summary>"\1.6\Core" becomes "1.6/Core/", and "/" becomes "".</summary>
    private static string Normal(string folder)
    {
        IEnumerable<string> parts = folder.Replace('\\', '/').Split('/').Where(part => part is not ("" or "."));
        return string.Concat(parts.Select(part => part + "/"));
    }

    /// <summary>The game only looks at the first two numbers.</summary>
    private static Version? ParseVersion(string text)
    {
        string[] parts = text.Split('.');
        return parts.Length >= 2 && int.TryParse(parts[0], out int major) && int.TryParse(parts[1], out int minor) && major >= 0 && minor >= 0
            ? new Version(major, minor) : null;
    }
}
