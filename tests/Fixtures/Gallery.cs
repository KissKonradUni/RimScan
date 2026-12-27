// Downloads a picture into the save folder. The address is reserved and never exists.
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Verse;

namespace Gallery;

public static class Pictures
{
    private static readonly string folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "Pictures");

    public static async Task Save() =>
        await File.WriteAllBytesAsync(Path.Combine(folder, "picture.png"), await new HttpClient().GetByteArrayAsync("https://example.invalid/picture.png"));
}
