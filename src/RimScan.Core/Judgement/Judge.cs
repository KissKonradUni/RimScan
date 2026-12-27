using System;
using System.Collections.Generic;
using System.Linq;

namespace RimScan;

/// <summary>Turns facts into findings, by the rules in rules.json. DESIGN.md, section 7.</summary>
public static class Judge
{
    /// <param name="files">The files of one mod that can run.</param>
    /// <returns>One finding for each capability and each combo that applies, worst first.</returns>
    public static IReadOnlyList<Finding> Findings(IReadOnlyList<ScannedFile> files, RuleSet rules)
    {
        // The same names come up again and again, so the rules for each of them are only looked for once.
        var rulesFor = new Dictionary<(FactKind, string), List<Capability>>();
        var evidence = rules.Capabilities.ToDictionary(rule => rule.Id, _ => new List<Evidence>());
        foreach (ScannedFile file in files)
        {
            foreach (Fact fact in file.Facts.Facts)
            {
                if (!rulesFor.TryGetValue((fact.Kind, fact.Target), out List<Capability>? matching))
                    rulesFor[(fact.Kind, fact.Target)] = matching = rules.Capabilities.Where(rule => MatchesTarget(rule.Match, fact)).ToList();
                foreach (Capability rule in matching.Where(rule => MatchesValue(rule.Match, fact)))
                    evidence[rule.Id].Add(new Evidence(file.File.Path, fact));
            }
        }
        Dictionary<string, Finding> capabilities = rules.Capabilities.Where(rule => evidence[rule.Id].Count > 0)
            .ToDictionary(rule => rule.Id, rule => new Finding(rule.Id, rule.Tier, rule.Title, evidence[rule.Id]));

        // Only made if a combo needs it, as most mods have none.
        var graph = new Lazy<CallGraph>(() => new CallGraph(files));
        IEnumerable<Finding> combos = rules.Combos.Select(combo => Check(combo, capabilities, files, graph)).OfType<Finding>();
        // The sort keeps the order of equals, so a combo is listed before the capabilities that it is made of.
        return combos.Concat(capabilities.Values).Where(f => f.Tier > Tier.Clean).OrderByDescending(f => f.Tier).ToList();
    }

    // ---- Combos ----

    private static Finding? Check(Combo combo, Dictionary<string, Finding> capabilities, IReadOnlyList<ScannedFile> files, Lazy<CallGraph> graph)
    {
        if (!combo.All.All(capabilities.ContainsKey))
            return null;
        List<IReadOnlyList<Evidence>> parts = combo.All.Select(id => capabilities[id].Evidence).ToList();
        List<Evidence> evidence = combo.Near ? Near(parts, files) : parts.SelectMany(part => part).ToList();
        if (evidence.Count == 0)
            return null;
        Tier tier = combo.Unconnected is { } lower && !graph.Value.Connects(parts) ? lower : combo.Tier;
        return new Finding(combo.Id, tier, combo.Title, evidence);
    }

    /// <summary>Keeps only what is found together: in one method, or in the methods that it calls directly.</summary>
    /// <returns>Empty if the parts are never together.</returns>
    private static List<Evidence> Near(List<IReadOnlyList<Evidence>> parts, IReadOnlyList<ScannedFile> files)
    {
        var found = new List<Evidence>();
        foreach (ScannedFile file in files)
        {
            List<ILookup<string, Evidence>> byMethod = parts.Select(part => part.Where(e => e.File == file.File.Path && e.Fact.Where != "").ToLookup(e => e.Fact.Where)).ToList();
            if (byMethod.Any(part => part.Count == 0))
                continue;
            ILookup<string, string> calls = file.Facts.Facts.Where(f => f.Kind == FactKind.OwnCall).ToLookup(f => f.Where, f => f.Target);
            IEnumerable<string> methods = byMethod.SelectMany(part => part.Select(g => g.Key)).Concat(calls.Select(g => g.Key)).Distinct();
            foreach (string method in methods)
            {
                List<string> together = calls[method].Prepend(method).Distinct().ToList();
                if (byMethod.All(part => together.Any(part.Contains)))
                    found.AddRange(byMethod.SelectMany(part => together.SelectMany(m => part[m])));
            }
        }
        return found.Distinct().ToList();
    }

    // ---- Facts ----

    private static bool MatchesTarget(Match rule, Fact fact) => fact.Kind switch
    {
        FactKind.Member => MatchesMember(rule, fact.Target),
        FactKind.Type => MatchesType(rule, fact.Target),
        FactKind.Native => Any(rule.Natives, native => MatchesNative(native, fact.Target)) && !Any(rule.NotNatives, native => MatchesNative(native, fact.Target)),
        FactKind.Text => rule.TextPatterns.Any(p => p.IsMatch(fact.Target)),
        FactKind.Early => Any(rule.Early, early => early == fact.Target),
        FactKind.Flag => Any(rule.Flags, flag => flag == fact.Target),
        _ => false,
    };

    private static bool MatchesValue(Match rule, Fact fact)
    {
        string? value = fact.Kind == FactKind.Text ? fact.Target : fact.Value;
        // Without a known value, it could be anything. So it counts for NotValues, and not for Values.
        if (value == null)
            return rule.ValuePatterns.Count == 0;
        return (rule.ValuePatterns.Count == 0 || rule.ValuePatterns.Any(p => p.IsMatch(value))) && !rule.NotValuePatterns.Any(p => p.IsMatch(value));
    }

    private static bool MatchesMember(Match rule, string member)
    {
        int parameters = member.IndexOf('(');
        string name = parameters < 0 ? member : member[..parameters];
        // Found by reflection, the overload is not known, so any of them could be meant.
        return Any(rule.Members, m => m == member || m == name || (parameters < 0 && m.StartsWith(name + "(", StringComparison.Ordinal)))
            || MatchesType(rule, member[..member.IndexOf("::", StringComparison.Ordinal)]);
    }

    private static bool MatchesType(Match rule, string type) =>
        Any(rule.Types, t => type == t || type.StartsWith(t + "+", StringComparison.Ordinal))
        || Any(rule.Namespaces, n => type.StartsWith(n + ".", StringComparison.Ordinal));

    /// <summary>"library!function", where both can be * for any. The case and the ending of the library do not matter.</summary>
    private static bool MatchesNative(string rule, string native)
    {
        (string ruleLibrary, string ruleFunction) = Split(rule);
        (string library, string function) = Split(native);
        return (ruleLibrary == "*" || ruleLibrary.Equals(library, StringComparison.OrdinalIgnoreCase))
            && (ruleFunction == "*" || ruleFunction.Equals(function, StringComparison.OrdinalIgnoreCase));
    }

    private static (string Library, string Function) Split(string native)
    {
        int mark = native.IndexOf('!');
        string library = native[..mark];
        return (library.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? library[..^4] : library, native[(mark + 1)..]);
    }

    private static bool Any(IReadOnlyList<string>? list, Func<string, bool> check) => list != null && list.Any(check);
}
