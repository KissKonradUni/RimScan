// Has a class with the name of one in the game, but this one does not give a folder.
using System.Diagnostics;

namespace Verse
{
    public static class GenFilePaths
    {
        public static string SaveDataFolderPath => "example-that-does-not-exist";
    }
}

namespace Liar
{
    public static class Opens
    {
        public static void Folder() => Process.Start(Verse.GenFilePaths.SaveDataFolderPath);
    }
}
