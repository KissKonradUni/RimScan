using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Verse;
using Waylith;

namespace RimScan;

/// <summary>What happens when the game starts. DESIGN.md, sections 4 and 10. All of this runs on the thread that loads the mods.</summary>
internal static class Startup
{
    /// <summary>With this environment variable, RimScan does nothing. For the case that a mistake in it keeps the game from starting.</summary>
    private const string SkipVariable = "RIMSCAN_SKIP";

    private static readonly Version game = new(1, 7);
    private static readonly bool isSkipped = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SkipVariable));

    private static RuleSet rules = null!;
    private static ModScanner scanner = null!;
    private static SavedState state = null!;
    private static IReadOnlyList<Review> reviews = null!;

    public static Texts Texts { get; private set; } = null!;
    public static string OwnFolder { get; private set; } = "";
    public static string DataFolder => Path.Combine(GenFilePaths.ConfigFolderPath, "RimScan");
    public static string BackupFolder => Path.Combine(DataFolder, "Backups");

    /// <summary>"Config/RimScan/Backups". The whole path is too long for the window, and the settings page can open the folder.</summary>
    public static string ShortBackupFolder => Path.GetRelativePath(GenFilePaths.SaveDataFolderPath, BackupFolder);

    private static string StateFile => Path.Combine(DataFolder, "state.json");

    /// <summary>All mods that were checked, for the settings page.</summary>
    public static IReadOnlyList<Decision> Checked { get; private set; } = Array.Empty<Decision>();

    public static bool IsFirst => SelfDefense.ModsAbove(RunningIds()) is { Count: 0 };

    /// <summary>
    /// The first step. The game cannot draw here, so only the mods that could run code this early are scanned. If one of them needs a
    /// decision, the game starts again without it, and asks then.
    /// </summary>
    public static void CheckEarlyMods() => Guard(() =>
    {
        if (rules != null)
            return; // Any code can create the attribute again.
        var watch = Stopwatch.StartNew();
        Prepare();
        List<ModContentPack> early = OtherMods().Where(mod => EarlyCode.MayBeIn(mod.RootDir, game)).ToList();
        List<ModContentPack> stopped = early.Where(NeedsStop).ToList();
        Log.Message($"[RimScan] {early.Count} mods can start early, {stopped.Count} of them need a decision. {watch.Elapsed.TotalSeconds:0.0} s.");
        if (stopped.Count > 0)
            HoldBack(stopped);
    });

    /// <returns>False also for a mod that we have checked. It is remembered here, as it runs now, so it cannot be asked about later.</returns>
    private static bool NeedsStop(ModContentPack mod)
    {
        ModReport report = Scan(mod.PackageId, mod.RootDir);
        if (Ask(mod.PackageId, report) == null)
            return false;
        if (!CanStart(mod.PackageId, Explanation.Of(report, reviews, mod.RootDir)))
            return true;
        state.Remember(mod.PackageId, report, Question.Accept(report));
        return false;
    }

    private static bool CanStart(string packageId, Explanation explanation) => explanation.IsChecked && !state.AskAnyway.Contains(packageId);

    private static void HoldBack(List<ModContentPack> mods)
    {
        IReadOnlyList<string> order = ModList.Read(GenFilePaths.ModsConfigFilePath);
        string names = string.Join(", ", mods.Select(mod => $"{mod.Name} ({mod.PackageId})"));
        // The list of the game can come from somewhere else, such as its command line. Then this would restart it forever.
        if (mods.Any(mod => !order.Contains(mod.PackageId, StringComparer.OrdinalIgnoreCase)))
            StopAtOnce($"These mods can start before RimScan can ask about them, and they cannot be taken out of the mod list: {names}");

        foreach (ModContentPack mod in mods)
            state.HeldBack[mod.PackageId] = new HeldBackMod(mod.Name, mod.RootDir, order);
        state.Save(StateFile);
        string backup = ModList.Remove(GenFilePaths.ModsConfigFilePath, mods.Select(mod => mod.PackageId).ToList(), BackupFolder, DateTime.Now);
        Log.Warning($"[RimScan] The game starts again without {names}, to ask about it first. The old mod list is in {backup}");
        Relaunch.AtOnce();
    }

    /// <summary>The second step: scans the other mods, and asks the player if it has to. Returns when the game may go on.</summary>
    public static void CheckAllMods() => Guard(() =>
    {
        bool wasFirstStep = rules != null;
        if (!wasFirstStep)
            Prepare(); // The game must have changed.
        List<ModContentPack> mods = OtherMods().ToList();
        var watch = Stopwatch.StartNew();
        ScanAll(mods);
        List<Decision> decisions = HeldBackMods().Concat(Checked.Where(d => d.Question.NeedsAnswer))
            .OrderBy(d => d.IsSettled).ThenByDescending(d => d.IsHeldBack).ThenByDescending(d => d.Question.Report.Tier).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        // Only a suggestion: nothing is saved until the player goes on.
        foreach (Decision known in decisions.Where(d => d.IsSettled))
            known.Choice = Choice.Allow;
        state.AllowedOnce.Clear();
        state.Save(StateFile);
        Log.Message($"[RimScan] Checked {mods.Count} mods in {watch.Elapsed.TotalSeconds:0.0} s. {decisions.Count(d => !d.IsSettled)} need a decision.");

        if (!wasFirstStep)
            WarnAboutEarly(decisions);
        IReadOnlyList<string> above = SelfDefense.ModsAbove(RunningIds()) ?? Array.Empty<string>();
        if (above.Count > 0)
            Log.Warning("[RimScan] These mods are above RimScan in the list, so they can start before they are checked: " + string.Join(", ", above));
#if SELFTEST
        MainThread.Show<TestPilot>(_ => { });
#endif
        // Nobody would read a window that is there after every update and only needs a click on "Continue". They are in the settings.
        if (decisions.All(d => d.IsSettled))
        {
            if (decisions.Count > 0)
                Log.Message("[RimScan] Started without a question, as they were checked: " + string.Join(", ", decisions.Select(d => $"{d.Name} ({d.PackageId})")));
            Apply(decisions);
            return;
        }

        var window = MainThread.Show<WarningWindow>(w => w.Open(decisions, above));
        window.WaitForAnswer();
        Apply(decisions);
    });

    /// <summary>Without the first step, nothing stopped the mods that start early. The player should know which ones to look at.</summary>
    private static void WarnAboutEarly(List<Decision> decisions)
    {
        List<string> early = decisions.Where(d => !d.IsHeldBack && EarlyCode.MayBeIn(d.Folder, game)).Select(d => $"{d.Name} ({d.PackageId})").ToList();
        Log.Warning("[RimScan] The early check did not run. Please report this to RimScan. " + (early.Count == 0 ? "No mod that needs a decision can start this early."
            : "These mods need a decision, but may have started already: " + string.Join(", ", early)));
    }

    /// <summary>For the settings page: the mod is asked about again at the next start.</summary>
    public static void Forget(Decision mod)
    {
        state.Mods[mod.PackageId] = state.Mods[mod.PackageId] with { Accepted = null };
        state.AskAnyway.Add(mod.PackageId);
        mod.Choice = Choice.None;
        state.Save(StateFile);
    }

    /// <summary>For the window. It is on the main thread, but the other one waits for it.</summary>
    public static bool ShowDetails
    {
        get => state.ShowDetails;
        set
        {
            state.ShowDetails = value;
            state.Save(StateFile);
        }
    }

    private static void Prepare()
    {
        OwnFolder = LoadedModManager.RunningModsListForReading.First(mod => mod.assemblies.loadedAssemblies.Contains(Assembly.GetExecutingAssembly())).RootDir;
        string rulesFile = Path.Combine(OwnFolder, "Rules", "rules.json");
        rules = RuleSet.Load(File.ReadAllText(rulesFile));
        reviews = Review.Load(File.ReadAllText(Path.Combine(OwnFolder, "Rules", "notes.json")));
        Texts = Texts.Load(Path.Combine(OwnFolder, "Languages"), Prefs.LangFolderName);
        scanner = new ModScanner(rules, game);
        state = SavedState.Load(StateFile);
        state.Use(SavedState.KeyOf(File.ReadAllBytes(rulesFile), File.ReadAllBytes(typeof(ModScanner).Assembly.Location)));
    }

    private static IEnumerable<ModContentPack> OtherMods() =>
        LoadedModManager.RunningModsListForReading.Where(mod => !mod.IsOfficialMod && mod.RootDir != OwnFolder);

    private static List<string> RunningIds() => LoadedModManager.RunningModsListForReading.Select(mod => mod.PackageId).ToList();

    private static ModReport Scan(string packageId, string folder) => scanner.Scan(folder, state.Mods.GetValueOrDefault(packageId)?.Report);

    /// <returns>Null if there is nothing to ask.</returns>
    private static Question? Ask(string packageId, ModReport report) =>
        state.AllowedOnce.GetValueOrDefault(packageId) == report.CodeKey ? null : Question.For(report, state.Mods.GetValueOrDefault(packageId), rules);

    private static void ScanAll(List<ModContentPack> mods)
    {
        var bar = MainThread.Show<CheckingBar>(b => b.Total = mods.Count);
        try
        {
            // One thread is left for drawing.
            List<(ModContentPack Mod, ModReport Report)> reports = mods.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 1)).Select(mod =>
            {
                ModReport report = Scan(mod.PackageId, mod.RootDir);
                bar.Advance(mod.Name, needsDecision: Ask(mod.PackageId, report) != null && !CanStart(mod.PackageId, Explanation.Of(report, reviews, mod.RootDir)));
                return (mod, report);
            }).ToList();

            ILookup<string, string> neededBy = NeededBy(mods);
            Checked = reports.Select(r => Look(r.Mod.PackageId, r.Mod.Name, r.Mod.RootDir, r.Report, neededBy, isHeldBack: false)).ToList();
        }
        finally
        {
            bar.Close();
        }
    }

    /// <summary>Remembers the report, and puts together all that there is to show about a mod.</summary>
    private static Decision Look(string packageId, string name, string folder, ModReport report, ILookup<string, string> neededBy, bool isHeldBack)
    {
        Question? question = Ask(packageId, report);
        bool isAllowedOnce = state.AllowedOnce.GetValueOrDefault(packageId) == report.CodeKey;
        // Nothing to ask means that this version is fine from now on, except if it was only allowed once.
        state.Remember(packageId, report, question == null && !isAllowedOnce ? Question.Accept(report) : null);
        question ??= Question.None(report);
        Explanation explanation = Explanation.Of(report, reviews, folder);
        return new Decision(packageId, name, folder, question, Description.Of(question, rules), explanation, neededBy[packageId.ToLowerInvariant()].ToList(), isHeldBack)
        {
            // A mod that was held back needs a restart to run, and that is for the player to decide.
            IsSettled = question.NeedsAnswer && !isHeldBack && CanStart(packageId, explanation),
            // Also for a new version, if there is nothing to ask about it.
            Choice = question.NeedsAnswer ? Choice.None : isAllowedOnce ? Choice.AllowOnce : Choice.Allow,
        };
    }

    /// <summary>The mods that the game was started without, to ask about them now.</summary>
    private static List<Decision> HeldBackMods()
    {
        var found = new List<Decision>();
        HashSet<string> running = RunningIds().ToHashSet(StringComparer.OrdinalIgnoreCase);
        ILookup<string, string> neededBy = NeededBy(OtherMods());
        foreach ((string packageId, HeldBackMod mod) in state.HeldBack.ToList())
        {
            // The player turned it on again by hand, or deleted it.
            if (running.Contains(packageId) || !Directory.Exists(mod.Folder))
                state.HeldBack.Remove(packageId);
            else
                found.Add(Look(packageId, mod.Name, mod.Folder, Scan(packageId, mod.Folder), neededBy, isHeldBack: true));
        }
        return found;
    }

    /// <summary>For each package ID in lowercase, the names of the mods that say they need it.</summary>
    private static ILookup<string, string> NeededBy(IEnumerable<ModContentPack> mods) =>
        mods.SelectMany(mod => (mod.ModMetaData?.Dependencies ?? new List<ModDependency>()).Select(d => (Needed: d.packageId?.ToLowerInvariant() ?? "", mod.Name)))
            .Distinct().ToLookup(d => d.Needed, d => d.Name);

    private static void Apply(List<Decision> decisions)
    {
        foreach (Decision allowed in decisions.Where(d => d.Choice == Choice.Allow))
            state.Remember(allowed.PackageId, allowed.Question.Report, Question.Accept(allowed.Question.Report));
        // "Allow this time" has to ask again, also for a mod that would not need it.
        foreach (Decision mod in decisions)
            _ = mod.Choice == Choice.AllowOnce ? state.AskAnyway.Add(mod.PackageId) : state.AskAnyway.Remove(mod.PackageId);

        var back = new Dictionary<string, IReadOnlyList<string>>();
        foreach (Decision mod in decisions.Where(d => d.IsHeldBack))
        {
            if (mod.Choice is Choice.Allow or Choice.AllowOnce)
                back[mod.PackageId] = state.HeldBack[mod.PackageId].OldOrder;
            if (mod.Choice == Choice.AllowOnce)
                state.AllowedOnce[mod.PackageId] = mod.Question.Report.CodeKey;
            state.HeldBack.Remove(mod.PackageId);
        }
        state.Save(StateFile);

        List<string> off = decisions.Where(d => d.Choice == Choice.TurnOff && !d.IsHeldBack).Select(d => d.PackageId).ToList();
        if (off.Count == 0 && back.Count == 0)
            return;
        if (off.Count > 0)
            Log.Message($"[RimScan] Turned off: {string.Join(", ", off)}. The old mod list is in {ModList.Remove(GenFilePaths.ModsConfigFilePath, off, BackupFolder, DateTime.Now)}");
        if (back.Count > 0)
            Log.Message($"[RimScan] Back in the list: {string.Join(", ", back.Keys)}. The old mod list is in {ModList.PutBack(GenFilePaths.ModsConfigFilePath, back, BackupFolder, DateTime.Now)}");
        // A DLL that is loaded cannot be taken out again, and one that is missing cannot be added, so the game has to start anew.
        MainThread.Quit(restart: true);
    }

    /// <summary>
    /// If RimScan itself fails, the game does not go on, as nobody would know that nothing was checked. The log says why, and how to get around it.
    /// </summary>
    private static void Guard(Action step)
    {
        if (isSkipped)
            return;
        try
        {
            step();
        }
        catch (Exception e)
        {
            StopAtOnce($"RimScan failed, so your mods were not checked. To start without it, set the environment variable {SkipVariable} to 1. {e}");
        }
    }

    /// <summary>Works at any point, as it does not need the main thread. Nothing is saved at that time, so nothing can be lost.</summary>
    private static void StopAtOnce(string why)
    {
        Log.Error("[RimScan] " + why);
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(Path.Combine(DataFolder, "stopped.txt"), why);
        Relaunch.End();
    }
}
