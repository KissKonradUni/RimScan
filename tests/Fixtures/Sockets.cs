// Makes sockets in many ways, and starts a program. Only the first two are certain to stay on this computer.
using System.Diagnostics;
using System.Net.Sockets;

namespace Sockets;

public static class Made
{
    public static Socket Local() => new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

    public static Socket InVariable()
    {
        AddressFamily family = AddressFamily.Unix;
        System.GC.KeepAlive(family);
        return new Socket(family, SocketType.Stream, ProtocolType.Unspecified);
    }

    public static Socket Online() => new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

    public static Socket NoFamily() => new(SocketType.Stream, ProtocolType.Tcp);

    public static Socket Given(AddressFamily family) => new(family, SocketType.Stream, ProtocolType.Unspecified);

    public static Socket Either(bool local) => new(local ? AddressFamily.Unix : AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Unspecified);

    public static Socket Changed(bool online)
    {
        AddressFamily family = AddressFamily.Unix;
        if (online)
            family = AddressFamily.InterNetwork;
        return new Socket(family, SocketType.Stream, ProtocolType.Unspecified);
    }

    public static object ByType() => typeof(Socket).GetConstructors()[0].Invoke(new object[] { SocketType.Stream, ProtocolType.Tcp });

    public static void Run() => Process.Start("example-that-does-not-exist");
}
