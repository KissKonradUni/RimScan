using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RimScan;

/// <summary>A version of a mod that needs no question any more: the player allowed it, or there was nothing to ask about.</summary>
/// <param name="Abilities">IDs of everything that was found in it.</param>
/// <param name="Tiers">How serious each of them was. Null if it was saved by the first version of RimScan.</param>
/// <param name="Folder">Name of its folder, which is the number of its page for a mod from the Workshop. Null like the tiers.</param>
public sealed record Accepted(string CodeKey, IReadOnlyList<string> Abilities, IReadOnlyDictionary<string, Tier>? Tiers = null, string? Folder = null)
{
    /// <summary>The worst tier if it is not known, as then nothing can be said to be worse now.</summary>
    public Tier TierOf(string id) => Tiers != null && Tiers.TryGetValue(id, out Tier tier) ? tier : Tier.Critical;

    public static IReadOnlyDictionary<string, Tier> TiersOf(ModReport report) => report.Findings.ToDictionary(f => f.Id, f => f.Tier);
}

/// <param name="Report">Of the last scan, so that a mod that did not change is not scanned again.</param>
/// <param name="Accepted">Null if the player never allowed any version.</param>
public sealed record ModState(ModReport Report, Accepted? Accepted);

/// <summary>
/// A mod that was taken out of the list because it starts too early to ask about it first. After a restart without it, the player decides.
/// </summary>
/// <param name="Folder">Of the mod, as the game does not know it while it is not active.</param>
/// <param name="OldOrder">All package IDs of the list that it was in, to put it back at the same place.</param>
public sealed record HeldBackMod(string Name, string Folder, IReadOnlyList<string> OldOrder);

/// <summary>What RimScan remembers from one start of the game to the next.</summary>
public sealed class SavedState
{
    private const int MaxEvidence = 20;

    private static readonly JsonSerializerOptions options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>Hash of the rules and the scanner that made the reports. Empty in a state from the first version of RimScan.</summary>
    public string ScannerKey { get; set; } = "";

    /// <summary>By package ID, in lowercase.</summary>
    public Dictionary<string, ModState> Mods { get; set; } = new();

    /// <summary>By package ID.</summary>
    public Dictionary<string, HeldBackMod> HeldBack { get; set; } = new();

    /// <summary>Versions that may start once without a question, by package ID. Only for mods that were held back, as those need a restart to run.</summary>
    public Dictionary<string, string> AllowedOnce { get; set; } = new();

    /// <summary>Package IDs of checked mods that the player wants to be asked about, although they would start without a question.</summary>
    public HashSet<string> AskAnyway { get; set; } = new();

    /// <summary>The player wants to see everything in the window, and not only what needs a decision.</summary>
    public bool ShowDetails { get; set; }

    /// <summary>A hash instead of a version number, as nobody can forget to raise it.</summary>
    /// <param name="parts">The files that decide what is found: the rules, and the DLL of the scanner.</param>
    public static string KeyOf(params byte[][] parts) =>
        Convert.ToHexString(SHA256.HashData(parts.SelectMany(SHA256.HashData).ToArray())).ToLowerInvariant();

    /// <summary>With other rules or another scanner than the last time, all mods are scanned again. What the player accepted stays.</summary>
    /// <param name="scannerKey">From <see cref="KeyOf"/>.</param>
    public void Use(string scannerKey)
    {
        if (ScannerKey == scannerKey)
            return;
        ScannerKey = scannerKey;
        // No mod has an empty key, so the scanner never takes such a report for a current one.
        foreach ((string packageId, ModState mod) in Mods.ToList())
            Mods[packageId] = mod with { Report = mod.Report with { FilesKey = "" } };
    }

    /// <param name="accepted">Null if nothing was decided. An older decision stays, to compare the next version with it.</param>
    public void Remember(string packageId, ModReport report, Accepted? accepted)
    {
        // Some findings have thousands of places. A few are enough to show.
        List<Finding> findings = report.Findings.Select(f => f with { Evidence = f.Evidence.Take(MaxEvidence).ToList() }).ToList();
        Mods[packageId] = new ModState(report with { Findings = findings }, accepted ?? Mods.GetValueOrDefault(packageId)?.Accepted);
    }

    /// <summary>A missing or broken file gives an empty state. The worst that can happen is that the player is asked again.</summary>
    public static SavedState Load(string file)
    {
        try
        {
            SavedState state = File.Exists(file) ? JsonSerializer.Deserialize<SavedState>(File.ReadAllText(file), options) ?? new SavedState() : new SavedState();
            state.AddMissingTiers();
            return state;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new SavedState();
        }
    }

    /// <summary>The first version of RimScan only saved the IDs. The report next to them still has the tiers, if it is of the same version.</summary>
    private void AddMissingTiers()
    {
        foreach ((string packageId, ModState mod) in Mods.ToList())
            if (mod.Accepted is { Tiers: null } accepted && accepted.CodeKey == mod.Report.CodeKey)
                Mods[packageId] = mod with { Accepted = accepted with { Tiers = Accepted.TiersOf(mod.Report), Folder = mod.Report.Name } };
    }

    public void Save(string file) => SafeFile.Write(file, JsonSerializer.Serialize(this, options));
}
