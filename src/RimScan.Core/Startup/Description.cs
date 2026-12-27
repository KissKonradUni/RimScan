using System.Collections.Generic;
using System.Linq;

namespace RimScan;

/// <summary>What the player is told about a mod. Only IDs, as the texts are in the language files under "Rule.(ID).Short" and "Rule.(ID).Long".</summary>
/// <param name="New">What it could not do in the version that was accepted last.</param>
/// <param name="Abilities">Everything else that is worth telling, the worst first.</param>
/// <param name="Together">Combos, and if RimScan found a connection between their parts.</param>
public sealed record Description(IReadOnlyList<string> New, IReadOnlyList<string> Abilities, IReadOnlyList<(string Id, bool IsConnected)> Together)
{
    /// <summary>For the list, where only the names of the abilities fit.</summary>
    public IEnumerable<string> All => New.Concat(Abilities);

    public static Description Of(Question question, RuleSet rules)
    {
        List<Finding> findings = question.Report.Findings.ToList();
        List<Combo> combos = rules.Combos.Where(c => findings.Any(f => f.Id == c.Id && f.Tier >= Tier.Suspicious)).ToList();
        // Harmless things are only told if they are new, or if they are a part of something bigger.
        List<string> worthTelling = findings.Where(f => rules.Capabilities.Any(c => c.Id == f.Id))
            .Where(f => f.Tier >= Tier.Suspicious || question.NewAbilities.Contains(f.Id) || combos.Any(c => c.All.Contains(f.Id))).Select(f => f.Id).ToList();
        return new Description(
            worthTelling.Where(question.NewAbilities.Contains).ToList(),
            worthTelling.Where(id => !question.NewAbilities.Contains(id)).ToList(),
            combos.Select(c => (c.Id, c.Unconnected == null || findings.First(f => f.Id == c.Id).Tier == c.Tier)).ToList());
    }
}
