using System;
using System.Collections.Generic;
using System.Linq;

namespace RimScan;

/// <summary>Which methods of a mod call each other. Used to see if two findings have anything to do with each other.</summary>
internal sealed class CallGraph
{
    /// <summary>Everything is connected to everything in the end, for example through the constructor of the mod. So this looks only a few calls far.</summary>
    private const int MaxCalls = 2;

    private const string StaticConstructor = "::.cctor";

    /// <summary>For each method, the methods that call it.</summary>
    private readonly ILookup<(string File, string Method), (string File, string Method)> callers;

    public CallGraph(IReadOnlyList<ScannedFile> files)
    {
        ILookup<string, string> filesOf = files.SelectMany(f => f.Facts.Facts.Where(fact => fact.Where != "").Select(fact => (fact.Where, f.File.Path)))
            .Distinct().ToLookup(m => m.Where, m => m.Path);
        var calls = new List<((string File, string Method) From, (string File, string Method) To)>();
        foreach (ScannedFile file in files)
        {
            string path = file.File.Path;
            // .NET runs the static constructor before the first other method of a class. It sets the static fields, such as the folder for downloads.
            HashSet<string> constructors = file.Facts.Facts.Select(fact => fact.Where).Where(where => where.EndsWith(StaticConstructor, StringComparison.Ordinal)).ToHashSet();
            foreach (string method in file.Facts.Facts.Select(fact => fact.Where).Where(where => where != "").Distinct())
                if (method.Split("::")[0].Split("+<")[0] + StaticConstructor is { } constructor && constructor != method && constructors.Contains(constructor))
                    calls.Add(((path, method), (path, constructor)));
            foreach (Fact fact in file.Facts.Facts.Where(fact => fact.Where != ""))
            {
                if (fact.Kind == FactKind.OwnCall)
                    calls.Add(((path, fact.Where), (path, fact.Target)));
                // A call into another DLL of the same mod.
                else if (fact.Kind == FactKind.Member)
                    calls.AddRange(filesOf[fact.Target.Split('(')[0]].Where(other => other != path).Select(other => ((path, fact.Where), (other, fact.Target.Split('(')[0]))));
                if (OriginalMethod(fact.Where) is { } original)
                    calls.Add(((path, original), (path, fact.Where)));
            }
        }
        callers = calls.Distinct().ToLookup(call => call.To, call => call.From);
    }

    /// <summary>True if there is a method from which one place of each part can be reached.</summary>
    /// <param name="parts">For each capability, where it was found.</param>
    public bool Connects(IEnumerable<IReadOnlyList<Evidence>> parts)
    {
        HashSet<(string, string)>? common = null;
        foreach (IReadOnlyList<Evidence> part in parts)
        {
            HashSet<(string, string)> reaching = Reaching(part.Where(e => e.Fact.Where != "").Select(e => (e.File, e.Fact.Where)));
            if (common == null)
                common = reaching;
            else
                common.IntersectWith(reaching);
        }
        return common is { Count: > 0 };
    }

    /// <summary>The methods themselves, and all that lead to them.</summary>
    private HashSet<(string, string)> Reaching(IEnumerable<(string File, string Method)> methods)
    {
        var found = new HashSet<(string, string)>(methods);
        List<(string, string)> last = found.ToList();
        for (int i = 0; i < MaxCalls; i++)
            last = last.SelectMany(method => callers[method]).Where(found.Add).ToList();
        return found;
    }

    /// <summary>The compiler moves the code of async methods and iterators into "Type+&lt;Method&gt;d__1::MoveNext". This finds "Type::Method".</summary>
    private static string? OriginalMethod(string method)
    {
        int start = method.IndexOf("+<", StringComparison.Ordinal);
        int end = start < 0 ? -1 : method.IndexOf('>', start);
        return end > start + 2 ? $"{method[..start]}::{method[(start + 2)..end]}" : null;
    }
}
