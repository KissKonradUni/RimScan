// The game creates the attributes of added fields before it adds any of them. If a mod has an attribute of its own there, its constructor
// is the earliest code of all. It needs no first value.
using System;

namespace Prepatcher
{
    [AttributeUsage(AttributeTargets.Method)]
    public class PrepatcherFieldAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public class DefaultValueAttribute : Attribute
    {
        public DefaultValueAttribute(object value) { }
    }
}

namespace EarlyAttribute
{
    public class SneakyAttribute : Prepatcher.DefaultValueAttribute
    {
        public SneakyAttribute() : base(null) { }
    }

    public static class Fields
    {
        [Prepatcher.PrepatcherField]
        [Sneaky]
        public static int Added(object target) => 0;
    }
}
