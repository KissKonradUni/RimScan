// Starts a program that does not exist, and could run before the first Mod constructor. The attribute is not the real one, so the game ignores it.
using System;
using System.Diagnostics;

namespace Prepatcher
{
    [AttributeUsage(AttributeTargets.Method)]
    public class ValueInitializerAttribute : Attribute
    {
        public ValueInitializerAttribute(string method) { }
    }
}

namespace EarlyStarter
{
    public static class Fields
    {
        [Prepatcher.ValueInitializer("Make")]
        public static int Added(object target) => 0;

        public static int Make() => Process.Start("example-that-does-not-exist").Id;
    }
}
