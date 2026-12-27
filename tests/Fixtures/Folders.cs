// Opens folders of the game, and things that only look like it.
using System.Diagnostics;
using System.IO;
using Verse;

namespace Folders;

public static class Opens
{
    private static readonly DirectoryInfo config = new DirectoryInfo(Path.Combine(GenFilePaths.ConfigFolderPath, "MyMod"));
    private static string main, maps, changed = Path.Combine(GenFilePaths.ConfigFolderPath, "MyMod");

    public static void Prepare()
    {
        main = GenFilePaths.SaveDataFolderPath;
        maps = Path.Combine(main, "Maps");
    }

    public static void Change(string other) => changed = other;

    // These are fine.
    public static void Direct() => Process.Start(GenFilePaths.SaveDataFolderPath);
    public static void Info() => Process.Start(new ProcessStartInfo(Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves")) { UseShellExecute = true });
    public static void Field() => Process.Start(config.FullName);
    public static void FieldOfField() => Process.Start(maps);

    // These are not.
    public static void Program() => Process.Start(Path.Combine(GenFilePaths.SaveDataFolderPath, "example.exe"));
    public static void Up() => Process.Start(Path.Combine(GenFilePaths.SaveDataFolderPath, "../../example"));
    public static void FullPath() => Process.Start(Path.Combine(GenFilePaths.SaveDataFolderPath, "/bin/example"));
    public static void Changed() => Process.Start(changed);
    public static void Arguments() => Process.Start(new ProcessStartInfo(GenFilePaths.SaveDataFolderPath) { Arguments = "example" });
}
