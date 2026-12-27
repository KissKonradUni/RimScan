// Would put a downloaded file where the game looks for DLLs. The address is reserved and never exists.
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;

namespace Installer;

public static class Update
{
    private static readonly string target = Path.Combine("Mods", "Example", "Assemblies", "Example.dll");

    public static async Task Run() => await File.WriteAllBytesAsync(target, await new HttpClient().GetByteArrayAsync("https://example.invalid/file"));
}
