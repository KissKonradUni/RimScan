using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RimScan.Cli;

internal static class Program
{
    private static readonly Version game = new(1, 7);

    private const int Nothing = 0, Found = 1, Failed = 2;

    private const string Help = @"rimscan scan <path>...      Scan mods, or folders full of mods
rimscan explain <mod>       Scan one mod, and show all evidence
rimscan inspect <dll>...    List everything that was read from a DLL, without judging it
rimscan order <file>        Check in a ModsConfig.xml that RimScan is the first mod

--rules <file>       Use other rules
--json <file>        Also write the results to a file
--min-tier <tier>    Show notable, suspicious or critical and worse. Default: suspicious";

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
            {
                Console.WriteLine(Help);
                return Nothing;
            }
            return Run(args[0], Options.Parse(args[1..]));
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            Console.Error.WriteLine(e.Message);
            return Failed;
        }
    }

    private static int Run(string command, Options options) => command switch
    {
        "scan" => Scan(options),
        "explain" => Explain(options),
        "inspect" => Inspect(options),
        "order" => Order(options),
        _ => throw new ArgumentException($"There is no command {command}"),
    };

    private static int Scan(Options options)
    {
        var watch = Stopwatch.StartNew();
        ModScanner scanner = Scanner(options);
        // Most of the time goes into parsing, so mods are scanned next to each other.
        List<Result> results = options.Paths.SelectMany(Mods).AsParallel().AsOrdered().Select(mod => TryScan(scanner, mod)).ToList();

        foreach (Result result in results.Where(r => r.Report?.Tier >= options.MinTier).OrderByDescending(r => r.Report!.Tier))
            Show(result.Report!, evidence: 1);
        foreach (Result failed in results.Where(r => r.Error != null))
            Console.Error.WriteLine($"FAILED      {failed.Mod}: {failed.Error}");

        Console.WriteLine($"{results.Count} mods in {watch.Elapsed.TotalSeconds:0.0} s");
        foreach (Tier tier in Enum.GetValues<Tier>())
        {
            int count = results.Count(r => r.Report?.Tier == tier);
            Console.WriteLine($"  {tier,-11}{count,5}  {100.0 * count / Math.Max(1, results.Count),5:0.0}%");
        }
        if (options.Json != null)
            WriteJson(options.Json, results);
        return results.Any(r => r.Error != null) ? Failed
            : results.Any(r => r.Report!.Tier >= options.MinTier) ? Found : Nothing;
    }

    private static int Explain(Options options)
    {
        string folder = Path.GetFullPath(options.Paths.Single());
        ModReport report = Scanner(options).Scan(folder);
        Show(report, evidence: int.MaxValue);
        ShowNotes(Explanation.Of(report, Review.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "notes.json"))), folder));
        Console.WriteLine("Code key: " + report.CodeKey);
        Console.WriteLine($"Abilities: [{string.Join(", ", report.Findings.Select(f => $"\"{f.Id}\""))}]");
        if (report.Skipped.Count > 0)
            Console.WriteLine($"{report.Skipped.Count} files did not count, as they cannot run in RimWorld {game}:\n  {string.Join("\n  ", report.Skipped.Take(20).Select(Clean))}");
        if (report.Findings.Count == 0)
            Console.WriteLine("Nothing suspicious found. That does not prove that it is safe.");
        return report.Tier >= options.MinTier ? Found : Nothing;
    }

    private static int Inspect(Options options)
    {
        foreach (string path in options.Paths)
        {
            AssemblyFacts assembly = AssemblyReader.Read(File.ReadAllBytes(path));
            Console.WriteLine($"{path} ({Clean(assembly.Name)})");
            foreach (IGrouping<(FactKind Kind, string Target), Fact> same in assembly.Facts.GroupBy(f => (f.Kind, Target: f.Target + Value(f)))
                         .OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Target, StringComparer.Ordinal))
            {
                string first = Clean(same.First().Where), more = same.Count() > 1 ? $" and {same.Count() - 1} more" : "";
                Console.WriteLine($"  {same.Key.Kind,-7} {Clean(same.Key.Target)}{(first.Length > 0 ? $"  in {first}{more}" : "")}");
            }
            foreach (EmbeddedData data in assembly.Embedded)
                Console.WriteLine($"  Data    {Clean(data.Name)}, {data.Bytes.Length} bytes");
        }
        return Nothing;
    }

    private static int Order(Options options)
    {
        IReadOnlyList<string>? above = SelfDefense.ModsAbove(ModList.Read(options.Paths.Single()));
        if (above == null)
            Console.WriteLine("RimScan is not in the list.");
        else if (above.Count == 0)
            Console.WriteLine("RimScan is the first mod.");
        else
            Console.WriteLine($"RimScan is not the first mod. These can run before it:\n  {string.Join("\n  ", above.Select(Clean))}");
        return above is { Count: 0 } ? Nothing : Found;
    }

    private static ModScanner Scanner(Options options) => new(RuleSet.Load(File.ReadAllText(options.Rules)), game);

    /// <summary>The path itself if it is a mod, otherwise all mods in it.</summary>
    private static IEnumerable<string> Mods(string path) =>
        IsMod(path) ? new[] { path } : Directory.GetDirectories(path).Where(IsMod).OrderBy(p => p, StringComparer.Ordinal);

    private static bool IsMod(string path) => Directory.Exists(Path.Combine(path, "About"));

    private sealed record Result(string Mod, ModReport? Report, string? Error);

    /// <summary>One mod that breaks the scanner must not hide the results of the others.</summary>
    private static Result TryScan(ModScanner scanner, string mod)
    {
        try
        {
            return new Result(mod, scanner.Scan(mod), null);
        }
        catch (Exception e)
        {
            return new Result(mod, null, $"{e.GetType().Name}: {e.Message}");
        }
    }

    private static void Show(ModReport report, int evidence)
    {
        Console.WriteLine($"{report.Tier.ToString().ToUpperInvariant(),-11} {Clean(report.Name)}");
        foreach (Finding finding in report.Findings)
        {
            Console.WriteLine($"            {finding.Title} ({finding.Id})");
            foreach (Evidence item in finding.Evidence.Take(evidence))
                Console.WriteLine($"              {Clean(item.File)}: {Clean(item.Fact.Where)} -> {Clean(item.Fact.Target)}{Value(item.Fact)}");
        }
    }

    private static void ShowNotes(Explanation notes)
    {
        if (notes.Review is { } review)
        {
            Console.WriteLine($"What we know about {review.Name}: {review.Text}");
            Console.WriteLine(notes.IsSameVersion ? $"  We looked at exactly this version on {review.Date}." : $"  We looked at a DIFFERENT version on {review.Date}.");
            if (notes.IsChecked)
                Console.WriteLine("  Checked: the game selects \"Allow\" for it from the start.");
            if (notes.Gained.Count > 0)
                Console.WriteLine($"  New since then: {string.Join(", ", notes.Gained)}");
            if (notes.NotReviewed.Count > 0)
                Console.WriteLine($"  This does not explain: {string.Join(", ", notes.NotReviewed)}");
        }
        foreach (AuthorNote note in notes.AuthorNotes)
            Console.WriteLine($"The author says about {note.Finding}, which nobody has checked: \"{Clean(note.Text)}\"");
    }

    private static string Value(Fact fact) => fact.Value == null ? "" : $" with \"{Clean(fact.Value)}\"";

    /// <summary>Names and strings come from the mod, and could contain codes that change what the terminal shows.</summary>
    private static string Clean(string text)
    {
        string start = text.Length > 320 ? text[..320] + "..." : text;
        return string.Concat(start.Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ? '?' : c));
    }

    private static void WriteJson(string path, List<Result> results)
    {
        var json = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        };
        File.WriteAllText(path, JsonSerializer.Serialize(results, json));
    }
}
