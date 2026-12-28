using System;
using System.IO;
using System.Xml;

namespace RimScan;

/// <summary>Reads XML that could be hostile.</summary>
internal static class SafeXml
{
    private const long MaxSize = 4 << 20;

    /// <exception cref="XmlException">It is broken, or has a DTD.</exception>
    /// <exception cref="InvalidDataException">It is far too large, or cannot be opened.</exception>
    public static XmlDocument Load(string path)
    {
        try
        {
            return LoadFile(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException("cannot be opened: " + e.Message, e);
        }
    }

    private static XmlDocument LoadFile(string path)
    {
        if (new FileInfo(path).Length > MaxSize)
            throw new InvalidDataException("far too large");
        // Without these two, an XML file could make us open other files or fill the memory.
        using XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit });
        var document = new XmlDocument { XmlResolver = null };
        document.Load(reader);
        return document;
    }
}
