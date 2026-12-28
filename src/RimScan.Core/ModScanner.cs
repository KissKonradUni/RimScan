using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace RimScan;

/// <summary>
/// Scans a whole mod folder. Files that cannot run in this version of the game do not count, unless the mod can load files by itself.
/// </summary>
public sealed class ModScanner
{
    /// <summary>Larger files are not read into memory. They become a finding instead.</summary>
    private const long MaxSize = 256 << 20;

    private const int StartSize = 4096;

    private readonly RuleSet rules;
    private readonly Version game;
    private readonly HashSet<string> known;

    /// <param name="game">For example 1.7.</param>
    public ModScanner(RuleSet rules, Version game)
    {
        (this.rules, this.game) = (rules, game);
        known = rules.KnownLibraries.SelectMany(l => l.Sha256).ToHashSet();
    }

    /// <summary>A runnable file that was read and hashed, but not looked into yet.</summary>
    /// <param name="Bytes">Null if it is no PE file, or if it is too large.</param>
    /// <param name="Closed">Why the file could not be opened. It may not be runnable at all, but nobody knows.</param>
    private sealed record RunnableFile(HashedFile File, FileKind Kind, byte[]? Bytes, Fact? Closed = null);

    /// <param name="mod">Folder of the mod.</param>
    /// <param name="last">The report of an earlier scan with the same rules. It is used again if no runnable file has changed.</param>
    public ModReport Scan(string mod, ModReport? last = null)
    {
        List<string> paths = ModFiles.All(mod);
        LoadFolders folders = LoadFolders.Of(mod, game);
        List<RunnableFile> runnable = paths.Select(path => Open(mod, path, canRun: !folders.CannotRun(path))).OfType<RunnableFile>().ToList();
        List<Fact> settings = OutsideFolders.Find(mod).Concat(SelfDefense.FindInAbout(mod))
            .Concat(ModFiles.ClosedFolders(mod).Select(folder => new Fact(FactKind.Flag, Flags.Unreadable, folder + " cannot be opened"))).ToList();
        List<HashedFile> hashed = runnable.Select(f => f.File).ToList();
        if (settings.Count > 0)
            hashed.Add(ModFolder(settings).File);
        string filesKey = CodeKey.Of(hashed);

        ModReport report = last?.FilesKey == filesKey ? last : Analyse(runnable, settings);
        return report with
        {
            Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(mod)),
            PackageId = PackageId(mod),
            FilesKey = filesKey,
            CodeKey = report.LoadsData ? CodeKey.Of(hashed.Concat(paths.Except(hashed.Select(f => f.Path)).Select(path => HashOnly(mod, path, true)))) : filesKey,
            AuthorNotes = AuthorNote.Read(mod),
        };
    }

    /// <returns>A report without the names and keys.</returns>
    private ModReport Analyse(List<RunnableFile> runnable, List<Fact> settings)
    {
        List<ScannedFile> files = runnable.SelectMany(f => WithEmbedded(Look(f))).ToList();
        if (settings.Count > 0)
            files.Add(ModFolder(settings));

        List<ScannedFile> counting = files.Where(f => f.File.CanRun).ToList();
        IReadOnlyList<Finding> findings = Judge.Findings(counting, rules);
        bool loadsData = CanLoadData(findings);
        if (loadsData && counting.Count < files.Count)
        {
            // It could load the other files itself, so now they all count.
            counting = files;
            findings = Judge.Findings(files, rules);
        }
        return new ModReport("", "", "", "", loadsData, findings, files.Except(counting).Select(f => f.File.Path).ToList(), Array.Empty<AuthorNote>());
    }

    private static string PackageId(string mod)
    {
        try
        {
            string about = Path.Combine(mod, "About", "About.xml");
            return File.Exists(about) ? SafeXml.Load(about).DocumentElement?["packageId"]?.InnerText.Trim().ToLowerInvariant() ?? "" : "";
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            return "";
        }
    }

    private bool CanLoadData(IReadOnlyList<Finding> findings) =>
        rules.Capabilities.Any(c => c.LoadsData && findings.Any(f => f.Id == c.Id));

    /// <returns>Null if the file cannot run.</returns>
    private static RunnableFile? Open(string mod, string path, bool canRun)
    {
        try
        {
            return OpenFile(mod, path, canRun);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The game only writes such a file into its log and goes on, so RimScan must not fail either.
            Fact why = ModFiles.IsDeadLink(Path.Combine(mod, path), out string target)
                ? new Fact(FactKind.Flag, Flags.DeadLink, "leads to " + target) : new Fact(FactKind.Flag, Flags.Unreadable, "cannot be opened");
            // The hash changes as soon as the file is there.
            return new RunnableFile(new HashedFile(path, Hex(SHA256.HashData(Encoding.UTF8.GetBytes(why.Target + " " + why.Where))), canRun), FileKind.NotRunnable, null, why);
        }
    }

    private static RunnableFile? OpenFile(string mod, string path, bool canRun)
    {
        using FileStream stream = File.OpenRead(Path.Combine(mod, path));
        byte[] bytes = ReadUpTo(stream, StartSize);
        bool startsLikePe = bytes.Length >= 2 && bytes[0] == 'M' && bytes[1] == 'Z';
        // The game tries to load anything with this name, so it is looked into even if it does not look like a DLL.
        bool isDll = path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        if (startsLikePe || isDll)
        {
            stream.Position = 0;
            if (stream.Length > MaxSize)
                return new RunnableFile(new HashedFile(path, Hex(SHA256.HashData(stream)), canRun), FileKind.Pe, null);
            bytes = ReadUpTo(stream, (int)MaxSize);
        }
        FileKind kind = FileKinds.Detect(bytes, path);
        if (kind == FileKind.NotRunnable && isDll)
            kind = FileKind.Pe;
        return kind switch
        {
            FileKind.NotRunnable => null,
            // What is hashed is what is looked into later, so the file cannot be swapped between the two.
            FileKind.Pe => new RunnableFile(new HashedFile(path, Hex(SHA256.HashData(bytes)), canRun), kind, bytes),
            _ => new RunnableFile(HashOnly(mod, path, canRun), kind, null),
        };
    }

    private ScannedFile Look(RunnableFile file)
    {
        if (file.Closed != null)
            return new ScannedFile(file.File, new AssemblyFacts("", new[] { file.Closed }, Array.Empty<EmbeddedData>()));
        // An official copy of a library. There is nothing to find in it, also not in the files inside of it.
        if (known.Contains(file.File.Sha256))
            return new ScannedFile(file.File, new AssemblyFacts("", Array.Empty<Fact>(), Array.Empty<EmbeddedData>()));

        AssemblyFacts facts = file.Kind switch
        {
            FileKind.Pe => file.Bytes == null ? Only(Flags.Unreadable, $"larger than {MaxSize >> 20} MB") : AssemblyReader.Read(file.Bytes),
            FileKind.Script => Only(Flags.Script),
            _ => Only(Flags.NativeBinary),
        };
        var more = new List<Fact>();
        if (FileKinds.HasMisleadingName(file.Kind, file.File.Path))
            more.Add(new Fact(FactKind.Flag, Flags.MisleadingName, ""));
        if (file.Bytes != null && SelfDefense.IsNamedIn(file.Bytes))
            more.Add(new Fact(FactKind.Flag, Flags.TouchesRimScan, ""));
        return new ScannedFile(file.File, more.Count == 0 ? facts : facts with { Facts = facts.Facts.Concat(more).ToList() });
    }

    /// <summary>The file, and all programs inside of it. A DLL can carry others as data, and load them while the game runs.</summary>
    private static List<ScannedFile> WithEmbedded(ScannedFile file)
    {
        var found = new List<ScannedFile> { file };
        // Hostile files can repeat the same data many times, and each copy again. Real ones are never larger than the file around them.
        long left = MaxSize;
        for (int i = 0; i < found.Count; i++)
        {
            foreach (EmbeddedData data in found[i].Facts.Embedded)
            {
                FileKind kind = FileKinds.Detect(data.Bytes.AsSpan(), "");
                if (kind == FileKind.NotRunnable)
                    continue;
                string path = $"{found[i].File.Path} > {data.Name}";
                left -= data.Bytes.Length;
                if (left < 0)
                {
                    found.Add(new ScannedFile(found[i].File with { Path = path }, Only(Flags.Unreadable, "too much data inside of each other")));
                    return found;
                }
                AssemblyFacts facts = kind == FileKind.Pe ? AssemblyReader.Read(data.Bytes.ToArray()) : Only(kind == FileKind.Script ? Flags.Script : Flags.NativeBinary);
                // It can run if the file around it can.
                found.Add(new ScannedFile(found[i].File with { Path = path, Sha256 = Hex(SHA256.HashData(data.Bytes.AsSpan())) }, facts));
            }
        }
        return found;
    }

    private static AssemblyFacts Only(string flag, string where = "") =>
        new("", new[] { new Fact(FactKind.Flag, flag, where) }, Array.Empty<EmbeddedData>());

    /// <summary>The hash is made from the facts, so that the code key changes with them.</summary>
    private static ScannedFile ModFolder(IReadOnlyList<Fact> facts)
    {
        byte[] text = Encoding.UTF8.GetBytes(string.Join("\n", facts.Select(f => f.Where)));
        return new ScannedFile(new HashedFile(".", Hex(SHA256.HashData(text))), new AssemblyFacts("", facts, Array.Empty<EmbeddedData>()));
    }

    private static HashedFile HashOnly(string mod, string path, bool canRun)
    {
        using FileStream stream = File.OpenRead(Path.Combine(mod, path));
        return new HashedFile(path, Hex(SHA256.HashData(stream)), canRun);
    }

    private static byte[] ReadUpTo(Stream stream, int count)
    {
        var buffer = new byte[(int)Math.Min(count, Math.Max(0, stream.Length - stream.Position))];
        return buffer[..stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)];
    }

    private static string Hex(byte[] hash) => Convert.ToHexString(hash).ToLowerInvariant();
}
