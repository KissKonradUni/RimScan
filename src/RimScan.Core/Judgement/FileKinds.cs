using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;

namespace RimScan;

public enum FileKind { NotRunnable, Pe, Elf, MachO, Script }

/// <summary>Decides if a file can run, from its content. DESIGN.md, section 5.</summary>
public static class FileKinds
{
    private static readonly string[] scripts = { ".bat", ".cmd", ".ps1", ".vbs", ".js", ".sh", ".py" };

    /// <summary>What mods normally contain, besides code.</summary>
    private static readonly string[] content =
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".psd", ".tga", ".dds", ".svg", ".ogg", ".wav", ".mp3", ".mp4", ".webm", ".ttf", ".otf",
        ".xml", ".txt", ".md", ".rtf", ".pdf", ".html", ".json", ".yml", ".yaml", ".csv", ".ini", ".cfg", ".log", ".zip", ".pdb", ".cs", ".rws",
    };

    /// <param name="bytes">The whole file if it starts with MZ, otherwise at least its first 4096 bytes. Can be empty.</param>
    /// <param name="name">Only scripts are found by their name.</param>
    public static FileKind Detect(ReadOnlySpan<byte> bytes, string name)
    {
        if (IsPe(bytes))
            return FileKind.Pe;
        if (bytes.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(bytes) == 0x7F454C46) // 7F "ELF"
            return FileKind.Elf;
        if (IsMachO(bytes))
            return FileKind.MachO;
        bool hasShebang = bytes.Length >= 2 && bytes[0] == '#' && bytes[1] == '!';
        return hasShebang || scripts.Contains(Path.GetExtension(name).ToLowerInvariant()) ? FileKind.Script : FileKind.NotRunnable;
    }

    /// <summary>
    /// A program that pretends to be something else, for example Chair.png. An ending that means nothing does not count, as many
    /// mods have old copies such as Mod.dll.bak in them.
    /// </summary>
    public static bool HasMisleadingName(FileKind kind, string path) =>
        kind is FileKind.Pe or FileKind.Elf or FileKind.MachO && content.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static bool IsPe(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 0x40 || bytes[0] != 'M' || bytes[1] != 'Z')
            return false;
        // Where the real header starts. The number can be anything in a hostile file.
        int header = BinaryPrimitives.ReadInt32LittleEndian(bytes[0x3C..]);
        return header >= 0 && header <= bytes.Length - 4 && BinaryPrimitives.ReadUInt32BigEndian(bytes[header..]) == 0x50450000; // "PE\0\0"
    }

    private static bool IsMachO(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4)
            return false;
        uint start = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        if (start is 0xFEEDFACE or 0xFEEDFACF or 0xCEFAEDFE or 0xCFFAEDFE)
            return true;
        // Files for more than one processor start like Java classes do. Next is the number of processors, or the version of Java, from 45 up.
        return start == 0xCAFEBABE && bytes.Length >= 8 && BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]) < 45;
    }
}
