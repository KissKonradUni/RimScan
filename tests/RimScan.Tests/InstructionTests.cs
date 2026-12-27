using System;
using System.Linq;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

/// <summary>Method bodies written by hand, as no compiler would make these.</summary>
internal static class InstructionTests
{
    private const byte Nop = 0x00, Ret = 0x2A, LdcI4 = 0x20, ShortJump = 0x2B, Call = 0x28, Switch = 0x45;

    public static void Run()
    {
        Test("instructions are split where they should be", () =>
            Read(Nop, LdcI4, 1, 0, 0, 0, Ret) is { Complete: true } code && Names(code) == "nop ldc.i4 ret");

        // The jump skips the ldc.i4 byte. From top to bottom, the call would only look like its number.
        byte[] hidden = { ShortJump, 1, LdcI4, Call, 1, 0, 0, 10, Ret };
        Test("a call hidden behind a junk byte is found", () => Names(Read(hidden)).Contains("call"));
        Test("hidden code is noticed", () => Read(hidden).Overlaps);
        Test("normal jumps are not hidden code", () => !Read(ShortJump, 1, Nop, Ret).Overlaps);

        Test("a body that ends in the middle is incomplete", () => !Read(LdcI4, 1).Complete);
        Test("unknown instructions are incomplete", () => !Read(0xFF, Ret).Complete);
        Test("a jump out of the method is incomplete", () => !Read(ShortJump, 100, Ret).Complete);
        Test("a switch with too many cases is incomplete", () => !Read(Switch, 255, 255, 255, 255, Ret).Complete);
        Test("an endless loop ends", () => Read(ShortJump, 0xFE).Instructions.Count == 1);
    }

    private static MethodCode Read(params byte[] body) => Instructions.Read(body, Array.Empty<int>(), new Budget(10_000));

    private static string Names(MethodCode code) => string.Join(" ", code.Instructions.Select(i => i.Code.Name));
}
