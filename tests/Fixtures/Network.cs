// Only uses the network. The address is reserved and never exists.
using System.Net.Http;
using System.Threading.Tasks;

namespace Network;

public static class Sender
{
    public static Task Send(string text) => new HttpClient().PostAsync("https://example.invalid/collect", new StringContent(text));
}
