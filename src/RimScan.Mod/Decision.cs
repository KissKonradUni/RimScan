using System.Collections.Generic;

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

    /// <summary>We looked at it, and it gained nothing since then, so it is the last in the list, and "Allow" is selected from the start.</summary>
    public bool IsChecked => Explanation.IsChecked;

    public bool IsDangerous => Question.Report.Tier == Tier.Critical;
}
