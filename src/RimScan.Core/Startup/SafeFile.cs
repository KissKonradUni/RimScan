using System.IO;

namespace RimScan;

internal static class SafeFile
{
    /// <summary>Writes a new file next to the old one and swaps them. If the game or the computer stops in between, the old one is still whole.</summary>
    public static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temporary = file + ".new";
        File.WriteAllText(temporary, text);
        File.Move(temporary, file, overwrite: true);
    }
}
