using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace RimScan;

/// <summary>Two simple questions: is RimScan the first mod, and does another mod want something from it?</summary>
public static class SelfDefense
{
    /// <summary>In lowercase, as the game writes it into ModsConfig.xml.</summary>
    public const string PackageId = "konrad.rimscan";

    private const string Name = "rimscan";

    /// <param name="activeMods">Package IDs in the order of ModsConfig.xml.</param>
    /// <returns>The mods above RimScan, which can run before it. Null if RimScan is not in the list at all.</returns>
    public static IReadOnlyList<string>? ModsAbove(IReadOnlyList<string> activeMods)
    {
        List<string> ids = activeMods.Select(id => id.Trim().ToLowerInvariant()).ToList();
        // The game adds this ending if there is a local copy with the same ID.
        int position = ids.FindIndex(id => id is PackageId or PackageId + "_steam");
        return position < 0 ? null : ids.Take(position).ToList();
    }

    /// <summary>
    /// Looks for our name anywhere in a DLL. A patch can name its target in a string, a reference, or an attribute, so this does not
    /// try to understand it. No mod has a good reason to know about RimScan.
    /// </summary>
    public static bool IsNamedIn(ReadOnlySpan<byte> file) => Contains(file, 1) || Contains(file, 2);

    /// <summary>Settings in About.xml that name RimScan, for example to be loaded before it.</summary>
    public static IReadOnlyList<Fact> FindInAbout(string mod)
    {
        string about = Path.Combine(mod, "About", "About.xml");
        if (!File.Exists(about))
            return Array.Empty<Fact>();
        try
        {
            XmlElement? root = SafeXml.Load(about).DocumentElement;
            return root == null ? Array.Empty<Fact>() : root.ChildNodes.OfType<XmlElement>()
                // To load after us is fine. Texts for people are, too.
                .Where(e => e.Name.StartsWith("loadBefore", StringComparison.OrdinalIgnoreCase) || e.Name.StartsWith("forceLoadBefore", StringComparison.OrdinalIgnoreCase)
                    || e.Name.StartsWith("incompatibleWith", StringComparison.OrdinalIgnoreCase) || e.Name.Equals("packageId", StringComparison.OrdinalIgnoreCase))
                .Where(e => e.InnerText.Contains(PackageId, StringComparison.OrdinalIgnoreCase))
                .Select(e => new Fact(FactKind.Flag, Flags.TouchesRimScan, "About.xml: " + e.Name)).ToList();
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            // Many old mods have a broken About.xml, and nothing in it can run. So this is no finding.
            return Array.Empty<Fact>();
        }
    }

    /// <param name="width">Bytes for each letter: 1 for names in metadata, and 2 for strings in the code.</param>
    private static bool Contains(ReadOnlySpan<byte> file, int width)
    {
        byte[] lower = Encoding.ASCII.GetBytes(Name), upper = Encoding.ASCII.GetBytes(Name.ToUpperInvariant());
        int last = file.Length - Name.Length * width;
        for (int start = 0; start <= last; start++)
        {
            // Jumps to the next possible first letter, which is much faster than looking at each byte.
            int next = file[start..].IndexOfAny(lower[0], upper[0]);
            if (next < 0 || (start += next) > last)
                return false;
            int i = 1;
            while (i < Name.Length && (file[start + i * width] == lower[i] || file[start + i * width] == upper[i]) && (width == 1 || file[start + i * width - 1] == 0))
                i++;
            if (i == Name.Length)
                return true;
        }
        return false;
    }
}
