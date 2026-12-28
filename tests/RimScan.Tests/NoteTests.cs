using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>Our explanations, and those of the authors.</summary>
internal static class NoteTests
{
    public static void Run()
    {
        IReadOnlyList<Review> shipped = Review.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "notes.json")));
        RuleSet rules = RulesTests.Shipped();
        HashSet<string> ids = rules.Capabilities.Select(c => c.Id).Concat(rules.Combos.Select(c => c.Id)).ToHashSet();
        Test("our notes only name rules that exist", () => shipped.All(r => r.Findings.Count > 0 && r.Findings.All(ids.Contains)));
        Test("each mod has one of our notes, under its ID in lowercase", () =>
            shipped.Select(r => r.PackageId).Distinct().Count() == shipped.Count && shipped.All(r => r.PackageId == r.PackageId.ToLowerInvariant()));

        var review = new Review("a.b", "A", "2026-01-01", "key", "Starts a tool.", new[] { "process.start" });
        Test("our note is found by package ID", () => Explain(review, "key", "process.start") is { Review: not null, IsSameVersion: true, NotReviewed.Count: 0 });
        Test("another version is noticed", () => Explain(review, "other", "process.start") is { Review: not null, IsSameVersion: false });
        Test("findings that we did not explain are listed", () => Explain(review, "key", "process.start", "net.webhook").NotReviewed.Single() == "net.webhook");

        Test("our notes name the abilities of all that they explain", () => shipped.All(r => (r.Abilities == null) == (r.WorkshopId == null)
            && (r.Abilities == null || (r.Findings.All(r.Abilities.Contains) && r.Abilities.All(ids.Contains)))));
        Checked(review with { WorkshopId = "123", Findings = new[] { "process.start", "file.write" }, Abilities = new[] { "process.start", "file.write" } });

        Test("a note from the author is read", () => Read("Opens the wiki.") == "Opens the wiki.");
        Test("it is one line without tags or hidden letters", () => Read("a\n\n  b &lt;color=green&gt;SAFE\u202E\u200B") == "a b color=greenSAFE");
        Test("it is cut off if it is too long", () => Read(new string('a', 5000))!.Length == 303);
        Test("it cannot name a web page", () => Read("See https://example.invalid") == null && Read("Join discord.GG/abc") == null);
        Test("a broken file is ignored", () => Notes("<RimScan><reason").Count == 0);
        Test("it is only shown for something that was found", () => Shown("process.start", Tier.Suspicious) == 1 && Shown("net.webhook", Tier.Suspicious) == 0);
        Test("it is never shown for a critical mod", () => Shown("process.start", Tier.Critical) == 0);
        Test("it does not change the tier or the key", () =>
        {
            using FakeMod with = new FakeMod().WithDll("Assemblies/A.dll", "Starter").With("About/RimScan.xml", "<RimScan><reason for=\"process.start\">Fine.</reason></RimScan>");
            using FakeMod without = new FakeMod().WithDll("Assemblies/A.dll", "Starter");
            var scanner = new ModScanner(rules, new Version(1, 7));
            (ModReport a, ModReport b) = (scanner.Scan(with.Folder), scanner.Scan(without.Folder));
            return a.AuthorNotes.Count == 1 && a.Tier == Tier.Suspicious && a.CodeKey == b.CodeKey;
        });
    }

    private static void Checked(Review review)
    {
        const string item = "/home/a/steamapps/workshop/content/294100/123";
        Explanation In(string folder, string key, params string[] findings) => Explanation.Of(Report(key, Tier.Suspicious, Array.Empty<AuthorNote>(), findings), new[] { review }, folder);
        Test("a mod is checked if we looked at exactly this code, wherever it is", () => In("/home/a/RimWorld/Mods/A", "key", "process.start").IsChecked);
        Test("an update is as well, if it gained nothing", () => In(item, "other", "process.start", "file.write") is { IsChecked: true, IsSameVersion: false, Gained.Count: 0 });
        Test("also if it can do less now", () => In(item, "other", "process.start").IsChecked);
        Test("an update that gained something is not, and says what", () => In(item, "other", "process.start", "net.any") is { IsChecked: false } e && e.Gained.Single() == "net.any");
        Test("a mod that only took the package ID is not", () => new[] { item + "4", "/home/a/RimWorld/Mods/123", "/home/a/content/294100/123" }.All(folder => In(folder, "other", "process.start") is { IsChecked: false, Gained.Count: 0 }));
        Test("nor one that can do more than we explained", () => !In(item, "key", "process.start", "net.webhook").IsChecked);
        Test("nor one that we never looked at", () => !Explanation.Of(Report("key", Tier.Suspicious, Array.Empty<AuthorNote>(), "process.start"), Array.Empty<Review>(), item).IsChecked);
        Test("nor a critical one, but it is known that we looked at it", () => Explanation.Of(Report("key", Tier.Critical, Array.Empty<AuthorNote>(), "process.start"), new[] { review }, item) is { IsChecked: false, IsLookedAt: true }
            && Explanation.Of(Report("other", Tier.Critical, Array.Empty<AuthorNote>(), "net.any"), new[] { review }, item) is { IsLookedAt: false });
        Test("a note without a Workshop number is only for its version", () => !Explanation.Of(Report("other", Tier.Suspicious, Array.Empty<AuthorNote>(), "process.start"), new[] { review with { WorkshopId = null } }, item).IsChecked);
        Test("the Workshop number is read on all systems", () => Explanation.WorkshopIdOf(@"C:\Steam\steamapps\workshop\content\294100\123\") == "123" && Explanation.WorkshopIdOf(item) == "123" && Explanation.WorkshopIdOf("123") == null);
    }

    private static Explanation Explain(Review review, string key, params string[] findings) =>
        Explanation.Of(Report(key, Tier.Suspicious, Array.Empty<AuthorNote>(), findings), new[] { review }, "");

    private static int Shown(string noteFor, Tier tier) =>
        Explanation.Of(Report("key", tier, new[] { new AuthorNote(noteFor, "Fine.") }, "process.start"), Array.Empty<Review>(), "").AuthorNotes.Count;

    private static ModReport Report(string key, Tier tier, IReadOnlyList<AuthorNote> notes, params string[] findings) =>
        new("A", "a.b", key, key, false, findings.Select(id => new Finding(id, tier, id, Array.Empty<Evidence>())).ToList(), Array.Empty<string>(), notes);

    private static string? Read(string text) => Notes($"<RimScan><reason for=\"process.start\">{text}</reason></RimScan>").SingleOrDefault()?.Text;

    private static IReadOnlyList<AuthorNote> Notes(string xml)
    {
        using FakeMod mod = new FakeMod().With("About/RimScan.xml", xml);
        return AuthorNote.Read(mod.Folder);
    }
}
