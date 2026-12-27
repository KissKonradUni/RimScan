using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>What reflection looks for, and what Process.Start gets.</summary>
internal static class TracerTests
{
    public static void Run()
    {
        AssemblyFacts assembly = AssemblyReader.Read(Fixtures.Dll("Reflection"));

        bool Finds(string member, string where) => assembly.Has(FactKind.Member, member, "Known::" + where);
        Test("Type.GetType and GetMethod count as a call", () => Finds("System.Diagnostics.Process::Start", "ByTypeName"));
        Test("so do typeof and names in variables", () => Finds("System.Diagnostics.Process::Kill", "ByTypeOf"));
        Test("so do the helpers of Harmony", () => Finds("Some.Hidden::Run", "ByHarmony"));
        Test("so does \"Type:Method\"", () => Finds("Some.Other::Go", "ByHarmonyText"));
        Test("setters are found under their real name", () => Finds("System.Diagnostics.Process::set_PriorityClass", "Setter"));
        Test("Activator.CreateInstance counts as a constructor", () => Finds("Some.Created::.ctor", "Create"));
        Test("names that are found are not unknown", () => !IsUnknown("Known::By") && !IsUnknown("Known::Create"));
        Test("a name that is put together from unknown parts is unknown", () => IsUnknown("Known::Joined"));
        Test("a decoded name is unknown", () => IsUnknown("Unknown::Decoded") && IsUnknown("Unknown::DecodedNearby"));

        Test("the text for Process.Start is found", () => Started("Page") == "https://example.invalid/wiki" && Started("Folder") == "xdg-open");
        Test("also if it is in a ProcessStartInfo", () => Started("Info") == "https://example.invalid/info");
        Test("a parameter is not known", () => Started("Something") == null);
        Test("the second argument is not taken for the first", () => Started("Tricky") == null);
        Test("a file name that is changed later is not known", () => Started("Either") == null);
        Test("a variable with two possible values is not known", () => Started("TwoValues") == null);

        bool IsUnknown(string where) => assembly.Has(FactKind.Flag, Flags.UnknownReflection, where);
        string? Started(string method) => assembly.Facts.Single(f => f.Target.StartsWith("System.Diagnostics.Process::Start(") && f.Where == "Reflection.Starts::" + method).Value;
    }
}
