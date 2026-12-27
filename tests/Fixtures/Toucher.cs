// Wants something from RimScan, but only says so in an attribute.
using System;

namespace Toucher;

[AttributeUsage(AttributeTargets.Class)]
public class PatchAttribute : Attribute
{
    public PatchAttribute(string target) { }
}

[Patch("RimScan.ModScanner")]
public static class Patches { }
