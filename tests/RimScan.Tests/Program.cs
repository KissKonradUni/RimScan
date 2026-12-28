using System;

namespace RimScan.Tests;

/// <summary>Runs all tests. No test framework, so that nothing has to be downloaded.</summary>
internal static class Program
{
    private static int passed, failed, missing;

    private static int Main()
    {
        InstructionTests.Run();
        ReaderTests.Run();
        OutsideFolderTests.Run();
        LoadFolderTests.Run();
        TracerTests.Run();
        LocalSocketTests.Run();
        SelfDefenseTests.Run();
        RulesTests.Run();
        JudgementTests.Run();
        NoteTests.Run();
        ShippedRulesTests.Run();
        TranslationTests.Run();
        StartupTests.Run();
        Console.WriteLine($"\n{passed} passed, {failed} failed, {missing} waiting for code that is not written yet");
        return failed > 0 ? 1 : 0;
    }

    internal static void Test(string what, Func<bool> check)
    {
        string result;
        try
        {
            bool ok = check();
            result = ok ? "PASS" : "FAIL";
            _ = ok ? passed++ : failed++;
        }
        catch (NotImplementedException)
        {
            result = "TODO";
            missing++;
        }
        catch (Exception e)
        {
            result = "FAIL";
            failed++;
            what += $" ({e.GetType().Name}: {e.Message})";
        }
        Console.WriteLine($"{result}  {what}");
    }
}
