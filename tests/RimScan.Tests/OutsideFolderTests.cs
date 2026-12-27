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
    }

    private static FakeMod LoadFolders(string folder) =>
        new FakeMod().With("LoadFolders.xml", $"<loadFolders><v1.7><li>{folder}</li></v1.7></loadFolders>");

    private static string? FlagOf(FakeMod mod)
    {
        using (mod)
            return OutsideFolders.Find(mod.Folder).SingleOrDefault()?.Target;
    }
}
