using System.Linq;
using System.Text;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

internal static class SelfDefenseTests
{
    public static void Run()
    {
        Test("RimScan at the top is first", () => Above("konrad.rimscan", "brrainz.harmony", "ludeon.rimworld") == "");
        Test("mods above RimScan are listed", () => Above("brrainz.harmony", "someone.evil", "Konrad.RimScan", "ludeon.rimworld") == "brrainz.harmony someone.evil");
        Test("the Workshop copy counts as RimScan", () => Above("konrad.rimscan_steam", "ludeon.rimworld") == "");
        Test("a similar name does not", () => Above("konrad.rimscan.fake", "ludeon.rimworld") == null);

        Test("our name is found in an attribute", () => SelfDefense.IsNamedIn(Fixtures.Dll("Toucher")));
        Test("in a string", () => SelfDefense.IsNamedIn(Encoding.Unicode.GetBytes("xx RIMscan.dll")));
        Test("and at the very end", () => SelfDefense.IsNamedIn(Encoding.ASCII.GetBytes("R rimrimscan")));
        Test("other DLLs do not have it", () => !SelfDefense.IsNamedIn(Fixtures.Dll("Reflection")) && !SelfDefense.IsNamedIn(Encoding.ASCII.GetBytes("RimSca")));

        Test("a mod that wants to load before RimScan is found", () => About("<loadBefore><li>Konrad.RimScan</li></loadBefore>"));
        Test("a mod that takes its package ID is found", () => About("<packageId>konrad.rimscan</packageId>"));
        Test("loading after RimScan is fine", () => !About("<loadAfter><li>Konrad.RimScan</li></loadAfter>"));
    }

    private static string? Above(params string[] mods) => SelfDefense.ModsAbove(mods) is { } above ? string.Join(" ", above) : null;

    private static bool About(string setting)
    {
        using FakeMod mod = new FakeMod().With("About/About.xml", $"<ModMetaData>{setting}</ModMetaData>");
        return SelfDefense.FindInAbout(mod.Folder).Any(f => f.Target == Flags.TouchesRimScan);
    }
}
