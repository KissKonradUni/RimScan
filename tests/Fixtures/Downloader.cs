// Downloads something and starts it, over a few methods. The address is reserved and never exists.
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;

namespace Downloader;

public static class Steps
{
    public static async Task Run()
    {
        string path = Path.GetTempFileName();
        await Fetch(path);
        Launch(path);
    }

    private static async Task Fetch(string path) => File.WriteAllBytes(path, await new HttpClient().GetByteArrayAsync("https://example.invalid/file"));

    private static void Launch(string path) => Process.Start(path);
}
