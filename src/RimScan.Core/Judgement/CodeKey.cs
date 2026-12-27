using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace RimScan;

/// <summary>Identifies the code of a mod. It changes if anything changes that can run. DESIGN.md, section 5.</summary>
public static class CodeKey
{
    /// <param name="files">The runnable files, or every file if the mod can load data as code. In any order.</param>
    /// <returns>64 hex digits in lowercase.</returns>
    public static string Of(IEnumerable<HashedFile> files)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        foreach (HashedFile file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            // Writes the length in front of each text, so no file name can look like the end of one and the start of the next.
            writer.Write(file.Path);
            writer.Write(file.Sha256);
            // A new LoadFolders.xml can activate a DLL that was there all the time.
            writer.Write(file.CanRun);
        }
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
    }
}
