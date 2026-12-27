using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>Which files count in RimWorld 1.7.</summary>
internal static class LoadFolderTests
{
    public static void Run()
    {
        Test("only the folder of this version counts", () => Counting(Mod("1.6", "1.7", "1.8")) == "1.7");
        Test("an older one counts if this version is missing", () => Counting(Mod("1.4", "1.6")) == "1.6");
        Test("a newer one counts if there is nothing else", () => Counting(Mod("1.8", "1.9")) == "1.8");
        Test("Common and the mod folder count", () => Counting(Mod(".", "1.7", "Common"), sameName: false) == "1.7 . Common");
        Test("of DLLs with the same name, only the one for this version counts", () => Counting(Mod(".", "1.7", "Common")) == "1.7");
        Test("in LoadFolders.xml, that is the last one", () => Counting(Mod("A", "B"), "<v1.7><li>A</li><li>B</li></v1.7>") == "B");
        Test("but it cannot be one with a condition", () => Counting(Mod("A", "B"), @"<v1.7><li>A</li><li IfModActive=""x.y"">B</li></v1.7>") == "A B");
        Test("build leftovers do not count", () => Counting(Mod("1.7", "Source/bin", "1.7/Source/obj")) == "1.7");
        Test("unusual folders do", () => Counting(Mod("1.7", "Lunar/Components", "1.7/Plugins", "1.6/Plugins")) == "1.7 1.7/Plugins Lunar/Components");

        Test("LoadFolders.xml decides if it is there", () => Counting(Mod("New", "1.7", "1.6"), "<v1.7><li>New</li></v1.7>") == "New");
        Test("its newest older entry counts if this version is missing", () =>
            Counting(Mod("A", "B"), "<v1.5><li>A</li></v1.5><v1.6><li>B</li></v1.6>") == "B");
        Test("its default is only for when there is no version", () =>
            Counting(Mod("A", "B"), "<default><li>A</li></default><v1.6><li>B</li></v1.6>") == "B" && Counting(Mod("A"), "<default><li>A</li></default>") == "A");
        Test("the mod folder does not count if it is not listed", () => Counting(Mod(".", "1.7"), "<v1.0><li>/</li></v1.0><v1.7><li>1.7</li></v1.7>") == "1.7");
        Test("a folder called v1.0 is for that version", () => Counting(Mod("1.7", "v1.0")) == "1.7");
        Test("folders with a condition count", () => Counting(Mod("A"), @"<v1.7><li IfModActive=""x.y"">A</li></v1.7><v1.6><li>A</li></v1.6>") == "A");
        Test("a folder inside of one for an old version can count", () => Counting(Mod("1.6", "1.6/Core"), "<v1.7><li>1.6/Core</li></v1.7><v1.6><li>1.6</li></v1.6>") == "1.6/Core");
        Test("even a folder called Source, if it is loaded", () => Counting(Mod("Source"), "<v1.7><li>Source</li></v1.7>") == "Source");
        Test("backslashes and other cases are understood", () => Counting(Mod("Old/A", "Old/B"), "<V1.7><li>\\old\\a</li></V1.7><v1.6><li>Old/B/</li></v1.6>") == "Old/A");
        Test("everything counts if it is broken", () => Counting(Mod("1.6", "1.7"), "<v1.7>") == "1.6 1.7");
    }

    /// <summary>A mod with one DLL in the Assemblies folder of each of these.</summary>
    private static FakeMod Mod(params string[] folders) => folders.Aggregate(new FakeMod(), (mod, folder) => mod.With(folder + "/Assemblies/A.dll", ""));

    /// <param name="sameName">False gives each DLL a name of its own.</param>
    private static string Counting(FakeMod mod, string? loadFolders = null, bool sameName = true)
    {
        using (mod)
        {
            foreach (string path in sameName ? new List<string>() : ModFiles.All(mod.Folder).Where(path => path.EndsWith("A.dll")).ToList())
                File.Move(Path.Combine(mod.Folder, path), Path.Combine(mod.Folder, path.Replace("A.dll", path.Length + "A.dll")));
            if (loadFolders != null)
                mod.With("LoadFolders.xml", $"<loadFolders>{loadFolders}</loadFolders>");
            LoadFolders folders = LoadFolders.Of(mod.Folder, new Version(1, 7));
            return string.Join(" ", ModFiles.All(mod.Folder).Where(path => path.EndsWith("A.dll") && !folders.CannotRun(path))
                .Select(path => path.StartsWith("Assemblies/") ? "." : path[..path.IndexOf("/Assemblies/")]));
        }
    }
}
