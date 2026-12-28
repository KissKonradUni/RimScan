using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>Whole mods against the real rules.json, so that a change in the rules cannot lose a pattern without anyone noticing.</summary>
internal static class ShippedRulesTests
{
    public static void Run()
    {
        Test("rules: a normal mod is clean", () => Scan(Mod("Plain")) is { Tier: Tier.Clean });
        Test("rules: networking alone is notable", () => Scan(Mod("Network")) is { Tier: Tier.Notable });
        Test("rules: starting an unknown program is suspicious", () => Scan(Mod("Starter")) is { Tier: Tier.Suspicious });
        Test("rules: downloading and starting is critical", () => Has(Mod("Downloader"), "combo.download-start", Tier.Critical));
        Test("rules: downloading pictures is notable, also without waiting", () =>
        {
            ModReport report = Scan(Mod("Gallery"));
            return report.Tier == Tier.Notable && report.Findings.Any(f => f.Id == "file.write") && report.Findings.Any(f => f.Id == "net.any");
        });
        Test("rules: downloading into a mod folder is suspicious, also if the folder is in a static field", () => Has(Mod("Installer"), "combo.download-install", Tier.Suspicious));
        Test("rules: over two DLLs that have nothing to do with each other, it is suspicious", () =>
            Has(Mod("Network").WithDll("Other/B.dll", "Starter"), "combo.download-start", Tier.Suspicious));
        Test("rules: a local socket is not the network, and the program it starts is still found", () =>
        {
            ModReport report = Scan(Mod("LocalSocket"));
            return report.Findings.Select(f => f.Id).OrderBy(id => id).SequenceEqual(new[] { "file.write", "process.start" });
        });
        Test("rules: a local socket does not hide another one", () => Has(Mod("Sockets"), "net.any", Tier.Notable) && Scan(Mod("Sockets")).Findings.Any(f => f.Id == "combo.download-start"));
        Test("rules: a local socket does not hide the network in another DLL", () =>
            Has(Mod("LocalSocket").WithDll("Other/B.dll", "Network"), "combo.download-start", Tier.Suspicious));
        Test("rules: opening a folder of the game is not even mentioned", () =>
        {
            string[] programs = Where(Scan(Mod("Folders")), "process.start");
            return programs.OrderBy(p => p).SequenceEqual(new[] { "Arguments", "Changed", "FullPath", "Program", "Up" }) && Where(Scan(Mod("Folders")), "process.open-folder").Length == 0;
        });
        Test("rules: a class that only has the name of the game's class is not trusted", () => Has(Mod("Liar"), "process.start", Tier.Suspicious));
        Test("rules: a DLL that is called Assembly-CSharp is not trusted", () =>
            Has(new FakeMod().WithDll("Assemblies/Assembly-CSharp.dll", "Starter"), "process.start", Tier.Suspicious));
        Test("rules: writing to the clipboard is notable", () => Scan(Mod("Clipboard")).Tier == Tier.Notable);
        Test("rules: loading bytes as code is suspicious", () => Has(Mod("Loader"), "code.load-bytes", Tier.Suspicious));
        Test("rules: native code is suspicious", () => Has(Mod("Native"), "native.call", Tier.Suspicious));
        Test("rules: every way to call native code is found", () =>
        {
            ModReport report = Scan(Mod("Native"));
            string[] where = report.Findings.Where(f => f.Id is "native.call" or "native.load").SelectMany(f => f.Evidence).Select(e => e.Fact.Where).Distinct().ToArray();
            return new[] { "VirtualAlloc", "Pointer", "Delegate" }.All(name => where.Contains("Native.Calls::" + name));
        });
        Test("rules: making memory executable is critical", () => Has(Mod("Native"), "native.memory", Tier.Critical));
        Test("rules: a DLL called .png is critical", () => Has(new FakeMod().WithDll("Textures/Chair.png", "Plain"), "file.disguised", Tier.Critical));
        Test("rules: an old copy of a DLL is not", () => Scan(new FakeMod().WithDll("Assemblies/A.dll.bak", "Plain")) is { Tier: Tier.Clean });
        Test("rules: a DLL inside of another DLL is scanned", () =>
            Scan(Mod("Carrier")).Findings.Single(f => f.Id == "process.start").Evidence.All(e => e.File == "Assemblies/A.dll > resource Inner.dll"));
        Test("rules: replacing the code of methods is suspicious", () => Has(Mod("Replacer"), "code.replace", Tier.Suspicious));
        Test("rules: touching RimScan is critical", () => Has(Mod("Toucher"), "rimscan.touch", Tier.Critical));
        Test("rules: loading before RimScan is critical", () => Has(
            new FakeMod().With("About/About.xml", "<ModMetaData><loadBefore><li>konrad.rimscan</li></loadBefore></ModMetaData>"), "rimscan.touch", Tier.Critical));
        Test("rules: opening a page is not starting a program", () =>
        {
            ModReport report = Scan(Mod("Reflection"));
            string[] pages = Where(report, "net.open-page"), programs = Where(report, "process.start");
            return pages.Contains("Page") && pages.Contains("Info") && !programs.Contains("Page") && !programs.Contains("Folder")
                && programs.Contains("Something") && programs.Contains("Tricky") && programs.Contains("Either") && programs.Contains("ByTypeName");
        });
        Test("rules: reflection with decoded names is suspicious, also one call away", () =>
        {
            string[] where = Where(Scan(Mod("Reflection")), "combo.reflection-decode");
            return where.Contains("Decoded") && where.Contains("DecodedNearby") && !where.Contains("Joined");
        });
    }

    private static FakeMod Mod(string fixture) => new FakeMod().WithDll("Assemblies/A.dll", fixture);

    private static ModReport Scan(FakeMod mod)
    {
        using (mod)
            return new ModScanner(RulesTests.Shipped(), new System.Version(1, 7)).Scan(mod.Folder);
    }

    private static bool Has(FakeMod mod, string id, Tier tier) => Scan(mod).Findings.Any(f => f.Id == id && f.Tier == tier);

    /// <summary>Names of the methods in which something was found.</summary>
    private static string[] Where(ModReport report, string id) =>
        report.Findings.Where(f => f.Id == id).SelectMany(f => f.Evidence).Select(e => e.Fact.Where.Split("::").Last()).ToArray();
}
