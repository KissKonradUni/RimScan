using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>Sockets that stay on this computer are not the network. Anything that could be more than that still is.</summary>
internal static class LocalSocketTests
{
    private const string Sockets = "System.Net.Sockets.";

    public static void Run()
    {
        AssemblyFacts made = AssemblyReader.Read(Fixtures.Dll("Sockets"));
        bool IsLocal(string method) => made.Facts.Single(f => f.Target.StartsWith(LocalSockets.Constructor + "(") && f.Where == "Sockets.Made::" + method).Value == LocalSockets.Local;
        Test("a Unix socket is local, also with its family in a variable", () => IsLocal("Local") && IsLocal("InVariable"));
        foreach (string method in new[] { "Online", "NoFamily", "Given", "Either", "Changed" })
            Test($"a socket is not local: {method}", () => !IsLocal(method));
        Test("asking for the type of a socket is found", () => made.Has(FactKind.Type, Sockets + "Socket", "Made::ByType"));
        Test("one socket that is not local is enough for all of them", () => !LocalSockets.AreAllLocal(made.Facts));

        AssemblyFacts local = AssemblyReader.Read(Fixtures.Dll("LocalSocket"));
        bool StaysLocalWith(FactKind kind, string target, string where = "Some::Method") => LocalSockets.AreAllLocal(local.Facts.Append(new Fact(kind, target, where)).ToList());
        Test("a DLL with only local sockets is believed", () => LocalSockets.AreAllLocal(local.Facts));
        Test("also if it does more with them", () => StaysLocalWith(FactKind.Member, Sockets + "Socket::Shutdown(System.Net.Sockets.SocketShutdown)"));
        Test("not with TcpClient", () => !StaysLocalWith(FactKind.Type, Sockets + "TcpClient", ""));
        Test("not with the static ConnectAsync, which makes a socket", () => !StaysLocalWith(FactKind.Member,
            Sockets + "Socket::ConnectAsync(System.Net.Sockets.SocketType,System.Net.Sockets.ProtocolType,System.Net.Sockets.SocketAsyncEventArgs)"));
        Test("not with a constructor from reflection", () => !StaysLocalWith(FactKind.Member, LocalSockets.Constructor));
        Test("not with a type from reflection", () => !StaysLocalWith(FactKind.Type, Sockets + "Socket"));
        Test("not with a method that cannot be read", () => !StaysLocalWith(FactKind.Flag, Flags.Unreadable));
        Test("not if it never makes the socket itself", () => !LocalSockets.AreAllLocal(local.Facts.Where(f => !f.Target.StartsWith(LocalSockets.Constructor)).ToList()));
    }
}
