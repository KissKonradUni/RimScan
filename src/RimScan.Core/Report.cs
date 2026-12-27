using System.Collections.Generic;
using System.Linq;

namespace RimScan;

/// <param name="Path">Inside the mod folder, with / between folders. A file inside of another one is "Outer.dll > resource Inner.dll".</param>
/// <param name="Sha256">64 hex digits in lowercase.</param>
/// <param name="CanRun">False if only another version of the game would load it, or if it is a leftover from building the mod.</param>
public sealed record HashedFile(string Path, string Sha256, bool CanRun = true);

/// <summary>A file that can run. There can also be one called ".", for what was found in the mod folder itself.</summary>
public sealed record ScannedFile(HashedFile File, AssemblyFacts Facts);

/// <summary>Where something was found.</summary>
public sealed record Evidence(string File, Fact Fact);

/// <param name="Id">Of the capability or combo in rules.json.</param>
public sealed record Finding(string Id, Tier Tier, string Title, IReadOnlyList<Evidence> Evidence);

/// <param name="Skipped">Runnable files that did not count, because they cannot run in this version of the game.</param>
/// <param name="FilesKey">Same as the code key, but only for the runnable files. It is enough to see if a mod has to be scanned again.</param>
/// <param name="LoadsData">It can turn data into code, so the code key covers every file.</param>
/// <param name="PackageId">From About.xml, in lowercase. Empty if there is none. Any mod can claim any ID.</param>
public sealed record ModReport(
    string Name, string PackageId, string CodeKey, string FilesKey, bool LoadsData, IReadOnlyList<Finding> Findings, IReadOnlyList<string> Skipped, IReadOnlyList<AuthorNote> AuthorNotes)
{
    /// <summary>The worst finding decides. They are not added up, or large mods would always look bad.</summary>
    public Tier Tier => Findings.Select(f => f.Tier).DefaultIfEmpty(Tier.Clean).Max();
}
