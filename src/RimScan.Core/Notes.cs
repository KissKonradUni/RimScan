using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;

namespace RimScan;

/// <summary>
/// Our own explanation why a mod is flagged, from notes.json. It is only something to read: it never changes a tier,
/// as anyone can give their mod the package ID of another one.
/// </summary>
/// <param name="PackageId">In lowercase.</param>
/// <param name="Date">When we looked at the mod.</param>
/// <param name="CodeKey">Of the version that we looked at.</param>
/// <param name="Findings">IDs of what the text explains.</param>
public sealed record Review(string PackageId, string Name, string Date, string CodeKey, string Text, IReadOnlyList<string> Findings)
{
    private static readonly JsonSerializerOptions options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <exception cref="InvalidDataException">Says what is wrong.</exception>
    public static IReadOnlyList<Review> Load(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<Review>>(json, options) ?? throw new InvalidDataException("The notes are empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The notes cannot be read: " + e.Message, e);
        }
    }
}

/// <summary>What the author of a mod says about one finding, from About/RimScan.xml. Nobody has checked if it is true.</summary>
public sealed record AuthorNote(string Finding, string Text)
{
    private const int MaxLength = 300;

    /// <summary>
    /// Reads &lt;RimScan&gt;&lt;reason for="process.start"&gt;Opens the wiki.&lt;/reason&gt;&lt;/RimScan&gt;.
    /// Malware would write the nicest notes of all, so they are kept short and plain, and cannot send anyone to a web page.
    /// </summary>
    public static IReadOnlyList<AuthorNote> Read(string mod)
    {
        string file = Path.Combine(mod, "About", "RimScan.xml");
        try
        {
            if (!File.Exists(file) || SafeXml.Load(file).DocumentElement is not { } root)
                return Array.Empty<AuthorNote>();
            return root.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "reason")
                .Select(e => new AuthorNote(e.GetAttribute("for"), Plain(e.InnerText))).Where(n => n.Text != "" && !HasAddress(n.Text))
                .GroupBy(n => n.Finding).Select(g => g.First()).ToList();
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            return Array.Empty<AuthorNote>();
        }
    }

    /// <summary>One line without anything that could change how it looks, such as colours, hidden letters or text that runs backwards.</summary>
    private static string Plain(string text)
    {
        IEnumerable<char> letters = text.Select(c => char.IsWhiteSpace(c) ? ' ' : c)
            .Where(c => c is not ('<' or '>') && char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate));
        string plain = string.Join(" ", string.Concat(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return plain.Length > MaxLength ? plain[..MaxLength] + "..." : plain;
    }

    private static bool HasAddress(string text) =>
        text.Contains("://") || text.Contains("www.", StringComparison.OrdinalIgnoreCase) || text.Contains("discord.gg", StringComparison.OrdinalIgnoreCase);
}

/// <summary>What to show next to the findings of one mod.</summary>
/// <param name="Review">Null if we never looked at the mod.</param>
/// <param name="IsSameVersion">We looked at exactly this code, and not at an older or newer version, or a mod that only has the same ID.</param>
/// <param name="NotReviewed">Serious findings that our text does not explain.</param>
/// <param name="AuthorNotes">Empty for a critical mod. Nobody should be talked into that.</param>
/// <param name="IsChecked">
/// We looked at everything that is flagged in exactly this code, so "Allow" is already selected. The package ID alone is never enough, as
/// any mod can use it, and an update could do something else with the same abilities. Never true for a critical mod.
/// </param>
public sealed record Explanation(Review? Review, bool IsSameVersion, IReadOnlyList<string> NotReviewed, IReadOnlyList<AuthorNote> AuthorNotes, bool IsChecked)
{
    public static Explanation Of(ModReport report, IReadOnlyList<Review> reviews)
    {
        Review? review = reviews.FirstOrDefault(r => r.PackageId == report.PackageId);
        List<string> serious = report.Findings.Where(f => f.Tier >= Tier.Suspicious).Select(f => f.Id).ToList();
        bool isSame = review?.CodeKey == report.CodeKey;
        List<string> notReviewed = serious.Except(review?.Findings ?? Array.Empty<string>()).ToList();
        return new Explanation(review, isSame, notReviewed,
            report.Tier == Tier.Critical ? Array.Empty<AuthorNote>() : report.AuthorNotes.Where(n => serious.Contains(n.Finding)).ToList(),
            IsChecked: isSame && notReviewed.Count == 0 && report.Tier == Tier.Suspicious);
    }
}
