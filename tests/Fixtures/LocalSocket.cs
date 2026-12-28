// Talks to another program on the same computer, saves what it says, and starts a program. The file and the program do not exist.
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;

namespace LocalSocket;

public static class Recorder
{
    public static void Record(string path)
    {
        using Stream stream = Connect();
        using FileStream file = File.Create(path);
        stream.CopyTo(file);
    }

    private static Stream Connect()
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint("/tmp/example-that-does-not-exist"));
            return new NetworkStream(socket, true);
        }
        catch (SocketException)
        {
            socket.Dispose();
            throw;
        }
    }

    public static void Run() => Process.Start("example-that-does-not-exist");
}
