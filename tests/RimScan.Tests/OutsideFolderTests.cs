using System;
using System.IO;
using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

internal static class OutsideFolderTests
{
    public static void Run()
    {
        foreach (string folder in new[] { "/", "\\", "1.7", "Common/Sub", "1.7/../Common", "." })
            Test($"LoadFolders.xml may use {folder}", () => FlagOf(LoadFolders(folder)) == null);
        foreach (string folder in new[] { "..", "../Other", "1.7/../../Other", "..\\Other", "/home/someone", "C:\\Users", "\\\\server\\share" })
            Test($"LoadFolders.xml may not use {folder}", () => FlagOf(LoadFolders(folder)) == Flags.OutsideFolder);

        Test("the case of the file name does not matter", () =>
            FlagOf(new FakeMod().With("loadfolders.XML", "<l><v1.7><li>../Other</li></v1.7></l>")) == Flags.OutsideFolder);
        Test("a broken LoadFolders.xml is unreadable", () => FlagOf(new FakeMod().With("LoadFolders.xml", "<loadFolders>")) == Flags.Unreadable);
        Test("a DTD is refused", () => FlagOf(new FakeMod().With("LoadFolders.xml", "<!DOCTYPE a [<!ENTITY b \"c\">]><a><v1.7><li>&b;</li></v1.7></a>")) == Flags.Unreadable);
        Test("a folder that is a link is found", () =>
        {
            var mod = new FakeMod();
            Directory.CreateSymbolicLink(Path.Combine(mod.Folder, "Assemblies"), Path.GetTempPath());
            return FlagOf(mod) == Flags.OutsideFolder;
        });
        Closed();
    }

    /// <summary>Files that cannot be opened. The game goes on without them, so RimScan has to, as well.</summary>
    private static void Closed()
    {
        var scanner = new ModScanner(RulesTests.Shipped(), new Version(1, 7));
        string Found(FakeMod mod) => string.Join(" ", scanner.Scan(mod.Folder).Findings.Where(f => f.Id.StartsWith("file.", StringComparison.Ordinal)).Select(f => f.Id));
        foreach (string path in new[] { "Assemblies/A.dll", "Textures/Chair.png", "About/Preview.png", "Assemblies" })
            Test($"a dead link is found and called that: {path}", () =>
            {
                using FakeMod mod = new FakeMod().WithLink(path, "missing/A.dll");
                return Found(mod) == "file.dead-link" && !EarlyCode.MayBeIn(mod.Folder, new Version(1, 7));
            });
        Test("a link to itself, too", () =>
        {
            using FakeMod mod = new FakeMod().WithLink("Assemblies/A.dll", "A.dll");
            return Found(mod) == "file.dead-link" && !EarlyCode.MayBeIn(mod.Folder, new Version(1, 7));
        });
        Test("a link that works is only what it leads to", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Other/B.dll", "Starter").WithLink("Assemblies/A.dll", "../Other/B.dll");
            return Found(mod) == "" && scanner.Scan(mod.Folder).Findings.Any(f => f.Id == "process.start" && f.Evidence.Any(e => e.File == "Assemblies/A.dll"));
        });
        Test("a dead link that starts to work changes the key", () =>
        {
            using FakeMod mod = new FakeMod().WithLink("Assemblies/A.dll", "../Other/B.dll");
            ModReport before = scanner.Scan(mod.Folder), after = scanner.Scan(mod.WithDll("Other/B.dll", "Starter").Folder, before);
            return before.CodeKey != after.CodeKey && before.Findings.Any(f => f.Id == "file.dead-link") && !after.Findings.Any(f => f.Id == "file.dead-link")
                && after.Findings.Any(f => f.Id == "process.start" && f.Evidence.Any(e => e.File == "Assemblies/A.dll"));
        });
        Test("a dead link does not hide the rest of the mod", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Assemblies/B.dll", "Starter").WithLink("Assemblies/A.dll", "missing.dll");
            return scanner.Scan(mod.Folder).Findings.Any(f => f.Id == "process.start");
        });
        Test("a dead link in place of a settings file is found", () => new[] { "About/About.xml", "LoadFolders.xml", "About/RimScan.xml" }.All(path =>
        {
            using FakeMod mod = new FakeMod().WithLink(path, "missing.xml");
            return Found(mod).Contains("file.dead-link");
        }));
        // Windows has other permissions, and root can open everything.
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
            return;
        Test("a file that may not be opened is unreadable, and counts as early", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Assemblies/A.dll", "Plain");
            Permit(Path.Combine(mod.Folder, "Assemblies/A.dll"), UnixFileMode.None);
            return Found(mod) == "file.unreadable" && EarlyCode.MayBeIn(mod.Folder, new Version(1, 7));
        });
        Test("a folder that may not be opened is, too, and does not hide the rest", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Assemblies/Sub/A.dll", "Plain").WithDll("Assemblies/B.dll", "Starter");
            string folder = Path.Combine(mod.Folder, "Assemblies/Sub");
            Permit(folder, UnixFileMode.None);
            try
            {
                return Found(mod) == "file.unreadable" && scanner.Scan(mod.Folder).Findings.Any(f => f.Id == "process.start") && !EarlyCode.MayBeIn(mod.Folder, new Version(1, 7));
            }
            finally
            {
                Permit(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        });
    }

    private static void Permit(string path, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, mode);
    }

    private static FakeMod LoadFolders(string folder) =>
        new FakeMod().With("LoadFolders.xml", $"<loadFolders><v1.7><li>{folder}</li></v1.7></loadFolders>");

    private static string? FlagOf(FakeMod mod)
    {
        using (mod)
            return OutsideFolders.Find(mod.Folder).SingleOrDefault()?.Target;
    }
}
