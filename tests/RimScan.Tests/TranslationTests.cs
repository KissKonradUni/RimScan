using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>The texts for players. A missing one would show up as a key in the middle of a warning.</summary>
internal static class TranslationTests
{
    public static void Run()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Languages");
        Dictionary<string, string> english = Read(Path.Combine(folder, "English"));
        RuleSet rules = RulesTests.Shipped();
        IReadOnlyList<Review> notes = Review.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "notes.json")));

        Test("each ability has a short and a long text", () => Missing(english,
            rules.Capabilities.Where(c => c.Tier > Tier.Clean).SelectMany(c => new[] { $"RimScan.Rule.{c.Id}.Short", $"RimScan.Rule.{c.Id}.Long" })) == "");
        Test("each combo has a text", () => Missing(english, rules.Combos.Select(c => $"RimScan.Rule.{c.Id}.Long")) == "");
        Test("each of our notes is there, word for word", () => notes.All(n => english.GetValueOrDefault("RimScan.Note." + n.PackageId) == n.Text));

        foreach (string path in Directory.GetDirectories(folder).Where(d => Path.GetFileName(d) != "English").OrderBy(d => d, StringComparer.Ordinal))
        {
            string language = Path.GetFileName(path);
            Dictionary<string, string> texts = Read(path);
            Test($"{language}: has the same texts as English", () => Same(Missing(texts, english.Keys) + Missing(english, texts.Keys)));
            Test($"{language}: has the same places for numbers and names", () => Same(string.Join(" ", texts.Where(t => english.ContainsKey(t.Key) && Places(t.Value) != Places(english[t.Key])).Select(t => t.Key))));
            Test($"{language}: has no empty texts, tags or line breaks", () => Same(string.Join(" ", texts.Where(t => t.Value.Trim() == "" || t.Value.IndexOfAny(new[] { '<', '>', '\n' }) >= 0).Select(t => t.Key))));
        }
    }

    private static Dictionary<string, string> Read(string language) =>
        XDocument.Load(Path.Combine(language, "Keyed", "RimScan.xml")).Root!.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value);

    private static string Missing(Dictionary<string, string> texts, IEnumerable<string> keys) => string.Join(" ", keys.Where(k => !texts.ContainsKey(k)));

    /// <summary>"{0}" and the like, in any order.</summary>
    private static string Places(string text) => string.Join("", Regex.Matches(text, @"\{\d\}").Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal));

    /// <param name="wrong">Names of the texts that are wrong, for the message.</param>
    private static bool Same(string wrong) => wrong == "" ? true : throw new InvalidDataException(wrong);
}
