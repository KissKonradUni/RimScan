// Looks for the part of RimWorld's runtime that replaces the code of methods. It does not exist in a normal .NET.
using System;

namespace Replacer;

public static class Finder
{
    public static Type Find() => typeof(object).Assembly.GetType("WaylithClr.MethodBodyTransformer");
}
