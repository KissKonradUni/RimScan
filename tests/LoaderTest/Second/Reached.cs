namespace RimScanTest;

/// <summary>Stands for any other mod: it only writes down that its code ran.</summary>
internal static class Reached
{
    public static void FirstValue() { }

    public static void Constructor() => Finish.AfterBoth();
}
