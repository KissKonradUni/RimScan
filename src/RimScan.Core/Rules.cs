using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RimScan;

/// <summary>From harmless to worst, so they can be compared with each other.</summary>
public enum Tier { Clean, Notable, Suspicious, Critical }

/// <summary>What is in rules.json.</summary>
public sealed record RuleSet(int RulesetVersion, IReadOnlyList<Capability> Capabilities, IReadOnlyList<Combo> Combos, IReadOnlyList<KnownLibrary> KnownLibraries)
{
    private static readonly JsonSerializerOptions options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Reads the rules, and refuses any mistake in them. A rule that is silently ignored would look like a clean scan.</summary>
    /// <exception cref="InvalidDataException">Says what is wrong.</exception>
    public static RuleSet Load(string json)
    {
        RuleSet rules;
        try
        {
            rules = JsonSerializer.Deserialize<RuleSet>(json, options) ?? throw new InvalidDataException("The rules are empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The rules cannot be read: " + e.Message, e);
        }
        List<string> problems = rules.Problems().ToList();
        return problems.Count == 0 ? rules : throw new InvalidDataException("The rules have mistakes:\n  " + string.Join("\n  ", problems));
    }

    private IEnumerable<string> Problems()
    {
        foreach (string id in Capabilities.Select(c => c.Id).Concat(Combos.Select(c => c.Id)).GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"{id} is there more than once";

        foreach (Capability capability in Capabilities)
            foreach (string problem in capability.Match.Problems())
                yield return $"{capability.Id}: {problem}";

        HashSet<string> known = Capabilities.Select(c => c.Id).ToHashSet();
        foreach (Combo combo in Combos)
        {
            if (combo.All.Count < 2)
                yield return $"{combo.Id}: needs at least two capabilities";
            foreach (string missing in combo.All.Where(id => !known.Contains(id)))
                yield return $"{combo.Id}: there is no capability {missing}";
        }

        foreach (KnownLibrary library in KnownLibraries.Where(l => l.Sha256.Count == 0 || !l.Sha256.All(hash => Regex.IsMatch(hash, @"\A[0-9a-f]{64}\z"))))
            yield return $"{library.Name}: needs hashes of 64 hex digits in lowercase";
    }
}

/// <summary>Something a mod can do. With the tier Clean it is never shown, but still counts for combos.</summary>
/// <param name="LoadsData">It can turn data into code, so the code key has to cover every file of the mod.</param>
/// <param name="AskWhenNew">The player is asked if an update adds it, even if its tier alone is not worth a question.</param>
public sealed record Capability(string Id, Tier Tier, string Title, Match Match, bool LoadsData = false, bool AskWhenNew = false);

/// <summary>Capabilities that are worse together. All of them have to be in the same mod, but not in the same DLL.</summary>
/// <param name="Near">They have to be in one method, or in methods that it calls directly.</param>
/// <param name="Unconnected">The tier if no code leads to all of them. Large mods can have two such things for reasons that are not related.</param>
public sealed record Combo(string Id, Tier Tier, string Title, IReadOnlyList<string> All, bool Near = false, Tier? Unconnected = null);

/// <summary>One release of a library that is allowed, such as Harmony. Only hashes from the official source belong in here.</summary>
/// <param name="Sha256">One for each of its files. A release has one for each version of .NET.</param>
public sealed record KnownLibrary(string Name, IReadOnlyList<string> Sha256);

/// <summary>Which facts belong to a capability. One hit in any of the lists is enough.</summary>
/// <param name="Members">"Some.Type::Method" for all overloads, or "Some.Type::Method(System.String)" for one of them.</param>
/// <param name="Types">Any use of the type, or of one of its members.</param>
/// <param name="Namespaces">Same, for all types in the namespace and in those below it.</param>
/// <param name="Natives">"library!function". Both can be * for any.</param>
/// <param name="NotNatives">Exceptions from Natives.</param>
/// <param name="Texts">Regular expressions for strings in the code. They ignore case.</param>
/// <param name="Early">Names from <see cref="RimScan.Early"/>.</param>
/// <param name="Flags">Names from <see cref="RimScan.Flags"/>.</param>
/// <param name="Values">Regular expressions for the text that a call gets. Only calls with such a text count.</param>
/// <param name="NotValues">The opposite. A call whose text is not known does count. For Texts, this is about the string itself.</param>
public sealed record Match(
    IReadOnlyList<string>? Members = null,
    IReadOnlyList<string>? Types = null,
    IReadOnlyList<string>? Namespaces = null,
    IReadOnlyList<string>? Natives = null,
    IReadOnlyList<string>? Texts = null,
    IReadOnlyList<string>? Early = null,
    IReadOnlyList<string>? Flags = null,
    IReadOnlyList<string>? Values = null,
    IReadOnlyList<string>? NotValues = null,
    IReadOnlyList<string>? NotNatives = null)
{
    private IReadOnlyList<Regex>? texts, values, notValues;

    /// <summary>Texts, ready to use. This kind of Regex takes linear time, so no string in a mod can make it hang.</summary>
    [JsonIgnore]
    public IReadOnlyList<Regex> TextPatterns => texts ??= Patterns(Texts);

    [JsonIgnore]
    public IReadOnlyList<Regex> ValuePatterns => values ??= Patterns(Values);

    [JsonIgnore]
    public IReadOnlyList<Regex> NotValuePatterns => notValues ??= Patterns(NotValues);

    private static IReadOnlyList<Regex> Patterns(IReadOnlyList<string>? expressions) => (expressions ?? Array.Empty<string>())
        .Select(t => new Regex(t, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)).ToList();

    internal IEnumerable<string> Problems()
    {
        var lists = new[] { Members, Types, Namespaces, Natives, Texts, Early, Flags };
        if (lists.All(l => l == null || l.Count == 0))
            yield return "matches nothing";
        if (lists.Append(Values).Append(NotValues).Any(l => l != null && l.Any(string.IsNullOrWhiteSpace)))
            yield return "has an empty entry";
        foreach (string member in (Members ?? Array.Empty<string>()).Where(m => !m.Contains("::")))
            yield return $"\"{member}\" needs :: between type and member";
        foreach (string native in (Natives ?? Array.Empty<string>()).Concat(NotNatives ?? Array.Empty<string>()).Where(n => !n.Contains('!')))
            yield return $"\"{native}\" needs ! between library and function";
        foreach (string early in (Early ?? Array.Empty<string>()).Except(RimScan.Early.All))
            yield return $"there is no early method called \"{early}\"";
        foreach (string flag in (Flags ?? Array.Empty<string>()).Except(RimScan.Flags.All))
            yield return $"there is no flag called \"{flag}\"";
        string? broken = null;
        try
        {
            _ = (TextPatterns, ValuePatterns, NotValuePatterns);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            broken = e.Message;
        }
        if (broken != null)
            yield return broken;
    }
}
