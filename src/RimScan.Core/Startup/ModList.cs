using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace RimScan;

/// <summary>ModsConfig.xml, the list of active mods. It is never changed without a backup.</summary>
public static class ModList
{
    private const int MaxBackups = 20;

    /// <exception cref="InvalidDataException">The file is not a list of mods.</exception>
    public static IReadOnlyList<string> Read(string file) => Nodes(Load(file), file).Select(mod => mod.InnerText.Trim()).ToList();

    /// <summary>Takes mods out of the list. The order of the others stays.</summary>
    /// <param name="packageIds">As they are in the file. The case does not matter.</param>
    /// <returns>Where the backup is.</returns>
    /// <exception cref="InvalidDataException">The file is not a list of mods. Nothing was changed.</exception>
    public static string Remove(string file, IReadOnlyCollection<string> packageIds, string backupFolder, DateTime now)
    {
        XmlDocument document = Load(file);
        List<XmlNode> nodes = Nodes(document, file);
        string backup = Backup(file, backupFolder, now);
        foreach (XmlNode mod in nodes.Where(mod => packageIds.Contains(mod.InnerText.Trim(), StringComparer.OrdinalIgnoreCase)))
            mod.ParentNode!.RemoveChild(mod);
        Save(document, file);
        return backup;
    }

    /// <summary>Puts mods into the list again, each one behind the mod that it was behind before.</summary>
    /// <param name="mods">Package IDs, with the whole list that each of them was in.</param>
    /// <returns>Where the backup is.</returns>
    /// <exception cref="InvalidDataException">The file is not a list of mods. Nothing was changed.</exception>
    public static string PutBack(string file, IReadOnlyDictionary<string, IReadOnlyList<string>> mods, string backupFolder, DateTime now)
    {
        XmlDocument document = Load(file);
        Nodes(document, file);
        string backup = Backup(file, backupFolder, now);
        // In the old order, so that two that were behind each other stay that way.
        foreach ((string packageId, IReadOnlyList<string> order) in mods.OrderBy(mod => IndexOf(mod.Value, mod.Key)))
        {
            List<XmlNode> nodes = Nodes(document, file);
            List<string> current = nodes.Select(node => node.InnerText.Trim()).ToList();
            if (IndexOf(current, packageId) >= 0)
                continue; // The player did it already.
            XmlNode added = document.CreateElement("li");
            added.InnerText = packageId;
            // The closest one above it that is still there. If there is none, it was the first.
            string? before = order.Take(Math.Max(0, IndexOf(order, packageId))).LastOrDefault(id => IndexOf(current, id) >= 0);
            XmlNode parent = nodes[0].ParentNode!;
            if (before == null)
                parent.InsertBefore(added, nodes[0]);
            else
                parent.InsertAfter(added, nodes[IndexOf(current, before)]);
        }
        Save(document, file);
        return backup;
    }

    private static int IndexOf(IReadOnlyList<string> ids, string id) => ids.ToList().FindIndex(other => other.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static void Save(XmlDocument document, string file)
    {
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        document.Save(text);
        // The writer names the encoding that it has in memory, which is not the one of the file.
        SafeFile.Write(file, text.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\""));
    }

    /// <summary>Copies the list, and deletes the oldest copies if there are too many.</summary>
    /// <returns>The path of the copy.</returns>
    public static string Backup(string file, string folder, DateTime now)
    {
        Directory.CreateDirectory(folder);
        string name = $"ModsConfig_{now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}", copy = Path.Combine(folder, name + ".xml");
        // Two changes in the same second must not lose the older list.
        for (int i = 2; File.Exists(copy); i++)
            copy = Path.Combine(folder, $"{name}_{i}.xml");
        File.Copy(file, copy);
        foreach (string old in Directory.GetFiles(folder, "ModsConfig_*.xml").OrderByDescending(f => f, StringComparer.Ordinal).Skip(MaxBackups))
            File.Delete(old);
        return copy;
    }

    private static XmlDocument Load(string file)
    {
        try
        {
            return SafeXml.Load(file);
        }
        catch (XmlException e)
        {
            throw new InvalidDataException($"{file} cannot be read: {e.Message}", e);
        }
    }

    private static List<XmlNode> Nodes(XmlDocument document, string file)
    {
        List<XmlNode> mods = document.SelectNodes("/ModsConfigData/activeMods/li")?.Cast<XmlNode>().ToList() ?? new List<XmlNode>();
        return mods.Count > 0 ? mods : throw new InvalidDataException($"{file} has no list of mods.");
    }
}
