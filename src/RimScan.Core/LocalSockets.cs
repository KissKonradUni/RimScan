using System;
using System.Collections.Generic;
using System.Linq;

namespace RimScan;

/// <summary>
/// A Unix socket is a file that programs on the same computer talk through, for example a mod and the profiler of .NET. It uses the same
/// classes as the network, but nothing can be downloaded with it. Only a DLL whose sockets are all proven to be like that is believed.
/// </summary>
internal static class LocalSockets
{
    /// <summary>The value of facts about such sockets, for the rules. Texts of a mod never become the value of a socket.</summary>
    public const string Local = "{local socket}";

    public const string Constructor = "System.Net.Sockets.Socket::.ctor";

    /// <summary>AddressFamily.Unix. A socket keeps its family, so one that starts with this can never go online.</summary>
    public const int UnixFamily = 1;

    private const string Namespace = "System.Net.Sockets.";

    /// <summary>What a local socket needs. Everything else in the namespace, such as TcpClient, could go online.</summary>
    private static readonly HashSet<string> harmless = new[]
    {
        "Socket", "UnixDomainSocketEndPoint", "NetworkStream", "AddressFamily", "SocketType", "ProtocolType", "SocketFlags", "SocketShutdown",
        "SocketOptionLevel", "SocketOptionName", "SelectMode", "SocketError", "SocketException",
    }.Select(name => Namespace + name).ToHashSet();

    public static bool IsSocketType(string type) => type.StartsWith(Namespace, StringComparison.Ordinal);

    /// <returns>The same facts. If all sockets are local, those about sockets have the value <see cref="Local"/>.</returns>
    public static IReadOnlyCollection<Fact> Mark(IReadOnlyCollection<Fact> facts) =>
        AreAllLocal(facts) ? facts.Select(f => IsAboutSockets(f) ? f with { Value = Local } : f).ToHashSet() : facts;

    public static bool AreAllLocal(IReadOnlyCollection<Fact> facts) =>
        // A DLL that makes no socket got it from somewhere else, and what could not be read could make any.
        facts.Any(f => IsConstructor(f)) && !facts.Any(f => f.Kind == FactKind.Flag && f.Target == Flags.Unreadable)
        && facts.Where(IsAboutSockets).All(IsHarmless);

    private static bool IsAboutSockets(Fact fact) => fact.Kind is FactKind.Type or FactKind.Member && IsSocketType(fact.Target);

    private static bool IsConstructor(Fact fact) => fact.Kind == FactKind.Member && fact.Target.StartsWith(Constructor, StringComparison.Ordinal);

    private static bool IsHarmless(Fact fact)
    {
        if (!harmless.Contains(fact.Target.Split("::")[0]))
            return false;
        // A type is only found in a method if the code asks for the type itself, and reflection can make any socket from that.
        if (fact.Kind == FactKind.Type)
            return fact.Where == "";
        // Reflection also finds members without their parameters.
        if (!fact.Target.Contains('('))
            return false;
        // This one is static, and makes a new socket for the network.
        if (fact.Target.StartsWith("System.Net.Sockets.Socket::ConnectAsync(System.Net.Sockets.SocketType,", StringComparison.Ordinal))
            return false;
        return !IsConstructor(fact) || fact.Value == Local;
    }
}
