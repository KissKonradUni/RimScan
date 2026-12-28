using System.Collections.Generic;
using System.Linq;

namespace RimScan;

/// <summary>A mod that the player has to decide about.</summary>
/// <param name="IsNewMod">RimScan has never seen it before.</param>
/// <param name="IsUpdate">An older version was accepted. False for a mod that the player has seen, but never decided about.</param>
/// <param name="NewAbilities">IDs of what it could not do in the version that was accepted last. Empty for a new mod.</param>
public sealed record Question(ModReport Report, bool IsNewMod, bool IsUpdate, IReadOnlyList<string> NewAbilities)
{
    /// <summary>False for a mod that is only listed.</summary>
    public bool NeedsAnswer { get; private init; } = true;

    /// <summary>The same version as before, but the rules now take something in it more seriously.</summary>
    public bool IsStricter { get; private init; }

    /// <summary>For a mod that there is nothing to ask about, to show it in a list.</summary>
    public static Question None(ModReport report) => new(report, false, false, new List<string>()) { NeedsAnswer = false };

    /// <returns>Null if there is nothing to ask.</returns>
    public static Question? For(ModReport now, ModState? before, RuleSet rules)
    {
        Accepted? accepted = before?.Accepted;
        List<Finding> serious = now.Findings.Where(f => f.Tier >= Tier.Suspicious).ToList();
        bool isSame = accepted?.CodeKey == now.CodeKey, isStricter = isSame && serious.Any(f => f.Tier > accepted!.TierOf(f.Id));
        List<string> added = accepted == null ? new List<string>() : now.Findings.Select(f => f.Id).Except(accepted.Abilities).ToList();
        // Each new version is asked about again. With new rules, the same version can have new or worse findings as well. For a mod that is
        // flagged, everything new counts, however harmless: the player allowed a list of abilities, and this is another list.
        if (isSame && !isStricter && (serious.Count == 0 || added.Count == 0))
            return null;

        // Some abilities are only worth a question if a mod suddenly has them. A chair that goes online is odd, a multiplayer mod is not.
        bool isSudden = rules.Capabilities.Any(c => c.AskWhenNew && added.Contains(c.Id));
        return serious.Count > 0 || isSudden ? new Question(now, before == null, accepted != null && !isSame, added) { IsStricter = isStricter } : null;
    }

    /// <summary>What is remembered when the player allows this version, or when there was nothing to ask.</summary>
    public static Accepted Accept(ModReport report) => new(report.CodeKey, report.Findings.Select(f => f.Id).ToList(), Accepted.TiersOf(report));
}
