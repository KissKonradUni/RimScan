using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace RimScan;

/// <summary>The texts for players, in their language. The game has not loaded its own languages yet when RimScan needs them.</summary>
public sealed class Texts
{
    private const string Prefix = "RimScan.";

    private readonly Dictionary<string, string> texts;

    private Texts(Dictionary<string, string> texts) => this.texts = texts;

    /// <param name="folder">With one folder for each language.</param>
    /// <param name="language">As the game calls it: "German (Deutsch)", or only "German". English fills in for everything that is missing.</param>
    public static Texts Load(string folder, string language)
    {
        Dictionary<string, string> texts = Read(Path.Combine(folder, "English"));
        string name = language.Split(" (")[0].Trim();
        // The name comes from a settings file, so it must not lead to another folder.
        string? own = Directory.GetDirectories(folder).FirstOrDefault(d => Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase));
        if (own != null)
            foreach ((string key, string text) in Read(own))
                texts[key] = text;
        return new Texts(texts);
    }

    public bool Has(string key) => texts.ContainsKey(key);

    /// <summary>A missing text gives its key, which is ugly, but better than an error in the middle of a warning.</summary>
    /// <param name="values">For {0} and {1}.</param>
    public string this[string key, params object[] values]
    {
        get
        {
            string text = texts.GetValueOrDefault(key, key);
            for (int i = 0; i < values.Length; i++)
                text = text.Replace("{" + i.ToString(CultureInfo.InvariantCulture) + "}", Convert.ToString(values[i], CultureInfo.InvariantCulture));
            return text;
        }
    }

    private static Dictionary<string, string> Read(string language)
    {
        var found = new Dictionary<string, string>();
        string file = Path.Combine(language, "Keyed", "RimScan.xml");
        try
        {
            if (File.Exists(file))
                foreach (XmlElement text in SafeXml.Load(file).DocumentElement!.ChildNodes.OfType<XmlElement>().Where(e => e.Name.StartsWith(Prefix, StringComparison.Ordinal)))
                    found[text.Name[Prefix.Length..]] = text.InnerText;
        }
        catch (Exception e) when (e is XmlException or InvalidDataException)
        {
            // Someone broke a translation. The English texts are still there.
        }
        return found;
    }
}
