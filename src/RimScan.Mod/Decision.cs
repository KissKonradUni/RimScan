using System.Collections.Generic;
using System.Linq;

namespace RimScan;

internal enum Choice { None, TurnOff, AllowOnce, Allow }

/// <summary>One mod in the warning window or on the settings page.</summary>
/// <param name="Folder">Of the mod.</param>
/// <param name="NeededBy">Names of the mods that say they need this one.</param>
/// <param name="IsHeldBack">It starts too early, so the game was started again without it. It is not active now.</param>
internal sealed record Decision(string PackageId, string Name, string Folder, Question Question, Description Description, Explanation Explanation,
    IReadOnlyList<string> NeededBy, bool IsHeldBack)
{
    public Choice Choice { get; set; }

    public bool IsDangerous => Question.Report.Tier == Tier.Critical;

    /// <summary>We looked at it, and it gained nothing since then.</summary>
    public bool IsChecked => Explanation.IsChecked;

    /// <summary>The same for a critical mod. It is not shown in red, but the player still has to decide.</summary>
    public bool IsKnownDanger => IsDangerous && Explanation.IsLookedAt;

    /// <summary>It can start without a question. "Allow" is selected from the start.</summary>
    public bool IsSettled { get; init; }

    /// <summary>IDs of what is new since the player allowed it, or since we looked at it. Only those that have a short name.</summary>
    public IEnumerable<string> Added => Question.NewAbilities.Concat(Explanation.Gained).Distinct().Where(id => Startup.Texts.Has($"Rule.{id}.Short"));

    /// <summary>Name of the picture. The colour is only strong if the player should be careful.</summary>
    public string Picture => IsKnownDanger ? "KnownDanger" : IsDangerous ? "Dangerous" : IsChecked ? "Checked" : "WorthALook";
}
