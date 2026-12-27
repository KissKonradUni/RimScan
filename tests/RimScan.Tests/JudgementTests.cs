using System;
using System.Collections.Generic;
using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>For the parts in Core/Judgement. Most of these come from DESIGN.md, section 12.</summary>
internal static class JudgementTests
{
    public static void Run()
    {
        Kinds();
        Keys();
        WholeMods();
    }

    private static void Kinds()
    {
        byte[] dll = Fixtures.Dll("Plain");
        Test("a DLL is found", () => FileKinds.Detect(dll, "Plain.dll") == FileKind.Pe);
        Test("a DLL called .png is found", () => FileKinds.Detect(dll, "Chair.png") == FileKind.Pe);
        Test("MZ alone is not a PE", () => FileKinds.Detect(new byte[] { (byte)'M', (byte)'Z' }, "a") == FileKind.NotRunnable);
        Test("a PE header outside of the file is no crash", () =>
        {
            var bad = new byte[64];
            (bad[0], bad[1], bad[0x3F]) = ((byte)'M', (byte)'Z', 0xFF);
            return FileKinds.Detect(bad, "a") == FileKind.NotRunnable;
        });
        Test("ELF is found", () => FileKinds.Detect(new byte[] { 0x7F, 0x45, 0x4C, 0x46, 2 }, "Chair.png") == FileKind.Elf);
        Test("Mach-O is found", () => FileKinds.Detect(new byte[] { 0xCF, 0xFA, 0xED, 0xFE, 7 }, "Chair.png") == FileKind.MachO);
        Test("#! is a script", () => FileKinds.Detect(Text("#!/bin/sh\n"), "Chair.png") == FileKind.Script);
        Test(".bat is a script", () => FileKinds.Detect(Text("echo hi"), "Setup.BAT") == FileKind.Script);
        Test("XML is not runnable", () => FileKinds.Detect(Text("<Defs />"), "Chairs.xml") == FileKind.NotRunnable);
        Test("an empty file is not runnable", () => FileKinds.Detect(Array.Empty<byte>(), "empty") == FileKind.NotRunnable);
    }

    private static void Keys()
    {
        var a = new HashedFile("Assemblies/A.dll", new string('a', 64));
        var b = new HashedFile("Assemblies/B.dll", new string('b', 64));
        Test("a key is 64 hex digits in lowercase", () => CodeKey.Of(new[] { a }) is { Length: 64 } key && key.All("0123456789abcdef".Contains));
        Test("the order of the files does not matter", () => CodeKey.Of(new[] { a, b }) == CodeKey.Of(new[] { b, a }));
        Test("content and path both matter", () => new[]
        {
            CodeKey.Of(new[] { a }), CodeKey.Of(new[] { a with { Sha256 = b.Sha256 } }), CodeKey.Of(new[] { a with { Path = "A.dll" } }),
        }.Distinct().Count() == 3);
        Test("a strange file name cannot look like two files", () =>
        {
            // Looks the same if the parts are only put behind each other, with a line break between files.
            var both = new HashedFile($"{a.Path}{a.Sha256}\n{b.Path}", b.Sha256);
            return CodeKey.Of(new[] { a, b }) != CodeKey.Of(new[] { both });
        });
    }

    private static void WholeMods()
    {
        RuleSet rules = RuleSet.Load(RulesTests.Json(
            @"{ ""id"": ""run"", ""tier"": ""suspicious"", ""title"": ""Runs"", ""match"": { ""members"": [""System.Diagnostics.Process::Start""] } },
              { ""id"": ""net"", ""tier"": ""notable"", ""title"": ""Net"", ""match"": { ""namespaces"": [""System.Net""] } },
              { ""id"": ""load"", ""tier"": ""notable"", ""title"": ""Load"", ""loadsData"": true, ""match"": { ""members"": [""System.Reflection.Assembly::Load(System.Byte[])""] } },
              { ""id"": ""broken"", ""tier"": ""suspicious"", ""title"": ""Broken"", ""match"": { ""flags"": [""unreadable""] } },
              { ""id"": ""outside"", ""tier"": ""suspicious"", ""title"": ""Outside"", ""match"": { ""flags"": [""outside-folder""] } }",
            @"{ ""id"": ""both"", ""tier"": ""critical"", ""title"": ""Both"", ""all"": [""run"", ""net""] }"));

        ModReport Scan(FakeMod mod)
        {
            using (mod)
                return new ModScanner(rules, new System.Version(1, 7)).Scan(mod.Folder);
        }

        Test("a normal mod is clean", () => Scan(new FakeMod().WithDll("Assemblies/A.dll", "Plain")) is { Tier: Tier.Clean, Findings.Count: 0 });
        Test("networking alone is notable", () => Scan(new FakeMod().WithDll("Assemblies/A.dll", "Network")).Tier == Tier.Notable);
        Test("a finding says where", () => Scan(new FakeMod().WithDll("Assemblies/A.dll", "Starter")).Findings.Single() is { Id: "run" } finding
            && finding.Evidence.Any(e => e.File == "Assemblies/A.dll" && e.Fact?.Where == "Starter.Runner::Run"));
        Test("a combo over two DLLs is critical, and comes first", () =>
            Scan(new FakeMod().WithDll("Assemblies/A.dll", "Network").WithDll("Assemblies/B.dll", "Starter")).Findings[0] is { Id: "both", Tier: Tier.Critical });
        Test("a known library is allowed, with everything inside of it", () =>
        {
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Fixtures.Dll("Carrier"))).ToLowerInvariant();
            RuleSet knowing = rules with { KnownLibraries = new[] { new KnownLibrary("Carrier", new[] { hash }) } };
            using FakeMod mod = new FakeMod().WithDll("Assemblies/A.dll", "Carrier");
            return new ModScanner(knowing, new Version(1, 7)).Scan(mod.Folder).Tier == Tier.Clean && Scan(new FakeMod().WithDll("Assemblies/A.dll", "Carrier")).Tier == Tier.Suspicious;
        });
        Test("a DLL that is cut off is a finding", () =>
            Scan(new FakeMod().With("Assemblies/A.dll", Fixtures.Dll("Plain")[..700])).Findings.Any(f => f.Id == "broken"));

        Test("a new texture does not change the key", () =>
            Scan(new FakeMod().WithDll("Assemblies/A.dll", "Plain").With("Chair.png", "1")).CodeKey
            == Scan(new FakeMod().WithDll("Assemblies/A.dll", "Plain").With("Chair.png", "2")).CodeKey);
        Test("it does if the mod can load data as code", () =>
            Scan(new FakeMod().WithDll("Assemblies/A.dll", "Loader").With("Chair.png", "1")).CodeKey
            != Scan(new FakeMod().WithDll("Assemblies/A.dll", "Loader").With("Chair.png", "2")).CodeKey);
        Test("a DLL for an old version does not count", () => Scan(OldAndNew("Plain")) is { Tier: Tier.Clean, Skipped.Count: 1 });
        Test("it does if the mod can load it by itself", () => Scan(OldAndNew("Loader")) is { Tier: Tier.Suspicious, Skipped.Count: 0 });
        Test("a DLL in an unusual folder counts", () =>
            Scan(new FakeMod().WithDll("1.7/Assemblies/A.dll", "Plain").WithDll("Lunar/Components/B.dll", "Starter")).Tier == Tier.Suspicious);
        Test("a LoadFolders.xml that activates another DLL changes the key", () => Scan(Choosing("One")).CodeKey != Scan(Choosing("Two")).CodeKey);
        Test("loading a folder from outside of the mod is a finding", () => Scan(new FakeMod()
            .With("LoadFolders.xml", "<loadFolders><v1.7><li>../Other</li></v1.7></loadFolders>")).Findings.Any(f => f.Id == "outside"));
    }

    private static FakeMod OldAndNew(string now) => new FakeMod().WithDll("1.7/Assemblies/A.dll", now).WithDll("1.5/Assemblies/B.dll", "Starter");

    private static FakeMod Choosing(string folder) => new FakeMod().WithDll("One/Assemblies/A.dll", "Plain").WithDll("Two/Assemblies/B.dll", "Starter")
        .With("LoadFolders.xml", $"<loadFolders><v1.6><li>One</li><li>Two</li></v1.6><v1.7><li>{folder}</li></v1.7></loadFolders>");

    private static byte[] Text(string text) => System.Text.Encoding.UTF8.GetBytes(text);
}
