using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>Everything that happens when the game starts, without the game.</summary>
internal static class StartupTests
{
    private static readonly RuleSet rules = RulesTests.Shipped();
    private static readonly Version game = new(1, 7);

    public static void Run()
    {
        Questions();
        Longer();
        Stricter();
        Descriptions();
        Cache();
        State();
        Lists();
        Languages();
        Test("code that runs early is noticed", () => MayBeEarly("EarlyBird") && MayBeEarly("EarlyAttribute") && !MayBeEarly("Starter"));
        Test("and found by the scanner", () => AssemblyReader.Read(Fixtures.Dll("EarlyBird")).Has(FactKind.Early, Early.FieldValue, "Fields::Added"));
        Test("an attribute of its own on an added field, too", () => AssemblyReader.Read(Fixtures.Dll("EarlyAttribute")).Has(FactKind.Early, Early.FieldValue, "SneakyAttribute::.ctor"));
        Test("an early DLL for an old version of the game does not matter", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("1.7/Assemblies/A.dll", "Plain").WithDll("1.5/Assemblies/B.dll", "EarlyBird");
            return !EarlyCode.MayBeIn(mod.Folder, game);
        });
    }

    private static void Questions()
    {
        ModReport clean = Report("v1"), starts = Report("v1", "process.start"), online = Report("v2", "net.any");
        Test("a clean mod is no question", () => Question.For(clean, null, rules) == null);
        Test("a mod that goes online from the start is no question", () => Question.For(online, null, rules) == null);
        Test("a suspicious new mod is one", () => Question.For(starts, null, rules) is { IsNewMod: true, NewAbilities.Count: 0 });
        Test("after an allow, it is no question any more", () => Question.For(starts, Allowed(starts), rules) == null);
        Test("nor after an update that can do nothing new", () => Question.For(starts with { CodeKey = "v2" }, Allowed(starts), rules) == null);
        Test("but another mod with the same package ID is one", () => Question.For(starts with { CodeKey = "v2", Name = "B" }, Allowed(starts), rules) is { IsUpdate: true });
        Test("without an allow, it stays one", () => Question.For(starts, new ModState(starts, null), rules) is { IsNewMod: false, IsUpdate: false });
        Test("an update that starts programs says what is new", () =>
            Question.For(Report("v2", "process.start", "net.any"), Allowed(clean), rules)?.NewAbilities.SequenceEqual(new[] { "process.start", "net.any" }) == true);
        Test("a mod that suddenly goes online is one", () => Question.For(online, Allowed(clean), rules)?.NewAbilities.Single() == "net.any");
        Test("a mod that suddenly writes files is not", () => Question.For(Report("v2", "file.write"), Allowed(clean), rules) == null);
        Test("new rules that find more in an allowed version are one", () => Question.For(Report("v1", "process.start", "native.call"), Allowed(starts), rules)?.NewAbilities.Single() == "native.call");
    }

    /// <summary>The player allowed a list of abilities. Any other list is another question.</summary>
    private static void Longer()
    {
        ModReport before = Report("v1", "process.start"), more = Report("v1", "process.start", "file.write");
        Test("an allowed mod with one more harmless finding is a question again", () => Question.For(more, Allowed(before), rules)?.NewAbilities.Single() == "file.write");
        Test("also after an update, and it says what is new", () => Question.For(more with { CodeKey = "v2" }, Allowed(before), rules) is { IsUpdate: true } q && q.NewAbilities.Single() == "file.write");
        Test("one finding less is no question", () => Question.For(before, Allowed(more), rules) == null);
        Test("a mod that was never flagged stays quiet", () => Question.For(Report("v1", "file.write"), Allowed(Report("v1")), rules) == null);
    }

    /// <summary>The rules changed, and take something in the same version of a mod more seriously than when it was allowed.</summary>
    private static void Stricter()
    {
        ModReport Rated(Tier tier) => Report("v1", "process.start") with { Findings = new[] { new Finding("process.start", tier, "", Array.Empty<Evidence>()) } };
        Test("a finding that is worse now is a question again", () => Question.For(Rated(Tier.Critical), Allowed(Rated(Tier.Suspicious)), rules) is { IsStricter: true, IsUpdate: false, NewAbilities.Count: 0 });
        Test("also one that was not worth a question before", () => Question.For(Rated(Tier.Suspicious), Allowed(Rated(Tier.Notable)), rules) is { IsStricter: true });
        Test("a finding that is less serious now is not", () => Question.For(Rated(Tier.Suspicious), Allowed(Rated(Tier.Critical)), rules) == null);
        Test("an update that is worse is an update, and not a stricter rule", () => Question.For(Rated(Tier.Critical) with { CodeKey = "v2" }, Allowed(Rated(Tier.Suspicious)), rules) is { IsStricter: false, IsUpdate: true });
        Test("a critical mod is asked about after each update", () => Question.For(Rated(Tier.Critical) with { CodeKey = "v2" }, Allowed(Rated(Tier.Critical)), rules) is { IsUpdate: true, NewAbilities.Count: 0 }
            && Question.For(Rated(Tier.Critical), Allowed(Rated(Tier.Critical)), rules) == null);
        Test("tiers are added to a state from the first version of RimScan", () => WithFolder(folder =>
        {
            string file = Path.Combine(folder, "state.json");
            new SavedState { Mods = { ["a.b"] = new ModState(Rated(Tier.Suspicious), new Accepted("v1", new[] { "process.start" })) } }.Save(file);
            File.WriteAllText(file, File.ReadAllText(file).Replace(",\"tiers\":null", "").Replace("\"scannerKey\":\"\"", "\"rulesetVersion\":3"));
            return !File.ReadAllText(file).Contains("tiers") && SavedState.Load(file).Mods["a.b"] is { } old
                && Question.For(Rated(Tier.Suspicious), old, rules) == null && Question.For(Rated(Tier.Critical), old, rules) is { IsStricter: true };
        }));
    }

    private static void Descriptions()
    {
        Description Of(ModState? before, params string[] findings) => Description.Of(Question.For(Report("v2", findings), before, rules)!, rules);
        Test("only what is worth telling is told", () => Of(null, "process.start", "file.write", "hidden.reflection") is { New.Count: 0 } d && d.Abilities.Single() == "process.start");
        Test("what is new comes first", () => Of(Allowed(Report("v1", "process.start")), "process.start", "net.any") is { } d && d.All.SequenceEqual(new[] { "net.any", "process.start" }) && d.New.Count == 1);
        Test("the parts of a combo are told, and if they are connected", () =>
        {
            using FakeMod apart = new FakeMod().WithDll("Assemblies/A.dll", "Network").WithDll("Assemblies/B.dll", "Starter"), together = new FakeMod().WithDll("Assemblies/A.dll", "Downloader");
            Description Scanned(FakeMod mod) => Description.Of(Question.For(new ModScanner(rules, game).Scan(mod.Folder), null, rules)!, rules);
            return Scanned(apart) is { } a && a.Abilities.Contains("net.any") && a.Together.Contains(("combo.download-start", false)) && Scanned(together).Together.Contains(("combo.download-start", true));
        });
    }

    private static void Cache()
    {
        var scanner = new ModScanner(rules, game);
        Test("a mod that did not change is not scanned again", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Assemblies/A.dll", "Starter");
            ModReport marked = scanner.Scan(mod.Folder) with { Findings = Array.Empty<Finding>() };
            return scanner.Scan(mod.Folder, marked).Findings.Count == 0;
        });
        Test("one that did is", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Assemblies/A.dll", "Plain");
            ModReport before = scanner.Scan(mod.Folder);
            return scanner.Scan(mod.WithDll("Assemblies/B.dll", "Starter").Folder, before).Findings.Any(f => f.Id == "process.start");
        });
        Test("a new texture changes the key of a mod that loads data, also from the cache", () =>
        {
            using FakeMod mod = new FakeMod().WithDll("Assemblies/A.dll", "Loader").With("Chair.png", "1");
            ModReport before = scanner.Scan(mod.Folder), after = scanner.Scan(mod.With("Chair.png", "2").Folder, before);
            return before.FilesKey == after.FilesKey && before.CodeKey != after.CodeKey;
        });
    }

    private static void State()
    {
        Test("the state is the same after saving and loading", () => WithFolder(folder =>
        {
            string file = Path.Combine(folder, "RimScan", "state.json");
            ModReport report = new ModScanner(rules, game).Scan(folder) with { Findings = Report("v1", "process.start").Findings };
            var state = new SavedState { ScannerKey = "now" };
            state.Remember("a.b", report, Question.Accept(report));
            state.Save(file);
            SavedState loaded = SavedState.Load(file);
            return Question.For(report, loaded.Mods["a.b"], rules) == null && loaded.Mods["a.b"].Report.FilesKey == report.FilesKey;
        }));
        Test("a scan does not forget what was allowed", () =>
        {
            var state = new SavedState();
            state.Remember("a.b", Report("v1", "process.start"), Question.Accept(Report("v1", "process.start")));
            state.Remember("a.b", Report("v2", "process.start"), null);
            return state.Mods["a.b"] is { Report.CodeKey: "v2", Accepted.CodeKey: "v1" };
        });
        Test("a mod that was held back is remembered", () => WithFolder(folder =>
        {
            string file = Path.Combine(folder, "state.json");
            new SavedState { HeldBack = { ["a.b"] = new HeldBackMod("A", folder, new[] { "x.y", "a.b" }) }, AllowedOnce = { ["c.d"] = "key" }, AskAnyway = { "e.f" }, ShowDetails = true }.Save(file);
            return SavedState.Load(file) is { } state && state.HeldBack["a.b"].OldOrder.SequenceEqual(new[] { "x.y", "a.b" }) && state.AllowedOnce["c.d"] == "key" && state.AskAnyway.Single() == "e.f" && state.ShowDetails;
        }));
        Test("reports from older rules are not used, but what was allowed stays", () =>
        {
            SavedState old = new() { ScannerKey = "before", Mods = { ["a.b"] = Allowed(Report("v1")) } }, current = new() { ScannerKey = "now", Mods = { ["a.b"] = Allowed(Report("v1")) } };
            old.Use("now");
            current.Use("now");
            return old.Mods["a.b"] is { Report.FilesKey: "", Accepted.CodeKey: "v1" } && old.ScannerKey == "now" && current.Mods["a.b"].Report.FilesKey == "v1";
        });
        Test("each change of the rules or the scanner gives another key", () =>
        {
            byte[] a = { 1 }, b = { 2 }, both = { 1, 2 };
            return new[] { SavedState.KeyOf(a, b), SavedState.KeyOf(b, a), SavedState.KeyOf(a, a), SavedState.KeyOf(both), SavedState.KeyOf(both, Array.Empty<byte>()) }.Distinct().Count() == 5
                && SavedState.KeyOf(a, b) == SavedState.KeyOf(a, b);
        });
        Test("a broken state is an empty one", () => WithFolder(folder =>
        {
            string file = Path.Combine(folder, "state.json");
            return new[] { "", "{", "null", "[]", @"{""mods"":{""a"":{}}}", @"{""mods"":null}" }.All(text =>
            {
                File.WriteAllText(file, text);
                return SavedState.Load(file).Mods.Count == 0;
            }) && SavedState.Load(Path.Combine(folder, "missing.json")).Mods.Count == 0;
        }));
    }

    private static void Lists()
    {
        const string list = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ModsConfigData>\n  <version>1.7</version>\n  <activeMods>\n    <li>konrad.rimscan</li>\n    <li>Some.Mod</li>\n    <li>b.c</li>\n  </activeMods>\n  <knownExpansions>\n    <li>some.mod</li>\n  </knownExpansions>\n</ModsConfigData>";
        var time = new DateTime(2026, 12, 27, 14, 51, 0);
        Test("the list of mods is read", () => WithFile(list, (file, _) => ModList.Read(file).SequenceEqual(new[] { "konrad.rimscan", "Some.Mod", "b.c" })));
        Test("a mod is taken out, and nothing else changes", () => WithFile(list, (file, folder) =>
        {
            ModList.Remove(file, new[] { "some.mod" }, Path.Combine(folder, "Backups"), time);
            string text = File.ReadAllText(file);
            return ModList.Read(file).SequenceEqual(new[] { "konrad.rimscan", "b.c" }) && text.Contains("<version>1.7</version>") && text.Contains("<li>some.mod</li>") && text.Contains("utf-8");
        }));
        Test("a mod comes back to its old place", () => new[] { "konrad.rimscan", "some.mod", "b.c" }.All(id => WithFile(list, (file, folder) =>
        {
            IReadOnlyList<string> order = ModList.Read(file);
            ModList.Remove(file, new[] { id }, folder, time);
            ModList.PutBack(file, new Dictionary<string, IReadOnlyList<string>> { [id] = order }, folder, time);
            return ModList.Read(file).SequenceEqual(order, StringComparer.OrdinalIgnoreCase);
        })));
        Test("two mods in a row do, too", () => WithFile(list, (file, folder) =>
        {
            IReadOnlyList<string> order = ModList.Read(file);
            ModList.Remove(file, new[] { "some.mod", "b.c" }, folder, time);
            ModList.PutBack(file, new Dictionary<string, IReadOnlyList<string>> { ["b.c"] = order, ["some.mod"] = order }, folder, time);
            return ModList.Read(file).SequenceEqual(order, StringComparer.OrdinalIgnoreCase);
        }));
        Test("a mod that the player put back already is not there twice", () => WithFile(list, (file, folder) =>
        {
            ModList.PutBack(file, new Dictionary<string, IReadOnlyList<string>> { ["SOME.mod"] = ModList.Read(file) }, folder, time);
            return ModList.Read(file).Count == 3;
        }));
        Test("the backup is the old file, byte for byte", () => WithFile(list, (file, folder) =>
        {
            byte[] before = File.ReadAllBytes(file);
            string backup = ModList.Remove(file, new[] { "b.c" }, Path.Combine(folder, "Backups"), time);
            return Path.GetFileName(backup) == "ModsConfig_2026-12-27_14-51-00.xml" && File.ReadAllBytes(backup).SequenceEqual(before);
        }));
        Test("two backups in the same second are both kept", () => WithFile(list, (file, folder) =>
        {
            string first = ModList.Remove(file, new[] { "b.c" }, Path.Combine(folder, "Backups"), time), second = ModList.Remove(file, new[] { "some.mod" }, Path.Combine(folder, "Backups"), time);
            return first != second && ModList.Read(first).Count == 3 && ModList.Read(second).Count == 2;
        }));
        Test("only the newest 20 backups are kept", () => WithFile(list, (file, folder) =>
        {
            for (int i = 0; i < 25; i++)
                ModList.Backup(file, Path.Combine(folder, "Backups"), time.AddMinutes(i));
            string[] kept = Directory.GetFiles(Path.Combine(folder, "Backups"));
            return kept.Length == 20 && kept.Any(f => f.Contains("15-15-00")) && !kept.Any(f => f.Contains("14-51-00"));
        }));
        Test("a broken list is refused, and stays as it is", () => new[] { "", "<ModsConfigData />", "no xml" }.All(text => WithFile(text, (file, folder) =>
        {
            try
            {
                ModList.Remove(file, new[] { "a.b" }, folder, time);
                return false;
            }
            catch (InvalidDataException)
            {
                return File.ReadAllText(file) == text;
            }
        })));
    }

    private static void Languages()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Languages");
        Test("the texts are in the language of the game", () => Texts.Load(folder, "German (Deutsch)")["Warning.Allow"] == "Erlauben" && Texts.Load(folder, "Hungarian")["Warning.Allow"] == "Engedélyezés");
        Test("Spanish and Latin American Spanish are not mixed up", () => Texts.Load(folder, "SpanishLatin (Español(Latinoamérica))")["Rule.data.credentials.Long"].Contains("computadora"));
        Test("an unknown language gives English", () => new[] { "Klingon", "unknown", "", "../English" }.All(name => Texts.Load(folder, name)["Warning.Allow"] == "Allow"));
        Test("numbers and names are put in", () => Texts.Load(folder, "English")["Warning.Decided", 3, 20] == "Decided: 3 of 20");
        Test("a missing text gives its key", () => Texts.Load(folder, "English")["Nothing.Here"] == "Nothing.Here");
    }

    private static ModReport Report(string key, params string[] findings) => new("A", "a.b", key, key, false,
        findings.Select(id => new Finding(id, rules.Capabilities.Single(c => c.Id == id).Tier, id, Array.Empty<Evidence>())).ToList(), Array.Empty<string>(), Array.Empty<AuthorNote>());

    private static ModState Allowed(ModReport report) => new(report, Question.Accept(report));

    private static bool MayBeEarly(string fixture)
    {
        using FakeMod mod = new FakeMod().WithDll("Assemblies/A.dll", fixture);
        return EarlyCode.MayBeIn(mod.Folder, game);
    }

    private static bool WithFolder(Func<string, bool> check)
    {
        using var folder = new FakeMod();
        return check(folder.Folder);
    }

    private static bool WithFile(string text, Func<string, string, bool> check) => WithFolder(folder =>
    {
        string file = Path.Combine(folder, "ModsConfig.xml");
        File.WriteAllText(file, text);
        return check(file, folder);
    });
}
