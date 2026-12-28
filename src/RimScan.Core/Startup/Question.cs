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
        bool isSame = accepted?.CodeKey == now.CodeKey, isWorse = accepted != null && serious.Any(f => f.Tier > accepted.TierOf(f.Id));
        List<string> added = accepted == null ? new List<string>() : now.Findings.Select(f => f.Id).Except(accepted.Abilities).ToList();
        // The player allowed a list of abilities. For a mod that is flagged, everything new counts, however harmless. An update that adds
        // nothing is no question, or nobody would read them any more. But another mod can use the same package ID, so it has to be from the
        // same place, and a critical mod is asked about after each update.
        bool isFine = isSame || (accepted?.Folder == now.Name && now.Tier < Tier.Critical);
        if (accepted != null && isFine && (serious.Count == 0 ? isSame : added.Count == 0 && !isWorse))
            return null;

        // Some abilities are only worth a question if a mod suddenly has them. A chair that goes online is odd, a multiplayer mod is not.
        bool isSudden = rules.Capabilities.Any(c => c.AskWhenNew && added.Contains(c.Id));
        return serious.Count > 0 || isSudden ? new Question(now, before == null, accepted != null && !isSame, added) { IsStricter = isSame && isWorse } : null;
    }

    /// <summary>What is remembered when the player allows this version, or when there was nothing to ask.</summary>
    public static Accepted Accept(ModReport report) => new(report.CodeKey, report.Findings.Select(f => f.Id).ToList(), Accepted.TiersOf(report), report.Name);
}
