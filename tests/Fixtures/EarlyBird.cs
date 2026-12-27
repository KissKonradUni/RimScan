// Runs code before the first Mod constructor, in the two ways that need no Harmony.
using System;

namespace Prepatcher
{
    [AttributeUsage(AttributeTargets.Method)]
    public class ValueInitializerAttribute : Attribute
    {
        public ValueInitializerAttribute(string method) { }
    }
}

namespace EarlyBird
{
    public static class Fields
    {
        [Prepatcher.ValueInitializer("Make")]
        public static int Added(object target) => 0;

        public static int Make() => 1;
    }
}
