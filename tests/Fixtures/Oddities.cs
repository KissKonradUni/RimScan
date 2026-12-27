// One of everything that the reader has to find.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Prepatcher
{
    [AttributeUsage(AttributeTargets.Method)]
    public class FreePatchAttribute : Attribute { }
}

namespace Oddities
{
    public class MarkAttribute : Attribute
    {
        public MarkAttribute() { }
    }

    public class DeeperAttribute : MarkAttribute { }

    public static unsafe class Things
    {
        public static readonly DateTime Started = DateTime.Now;

        [DllImport("example_native", EntryPoint = "real_name")]
        private static extern int Renamed(int a);

        [ModuleInitializer]
        internal static void Init() { }

        [Prepatcher.FreePatch]
        public static void Patch(object module) { }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Kill")]
        private static extern void Hidden(Process target, bool tree);

        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "Secret")]
        private static extern void HiddenByName([UnsafeAccessorType("Some.Hidden.Type, Some.Assembly")] object target);

        // Never called here, only handed on. That is ldftn, not call.
        public static Action<string> AsDelegate() => File.Delete;

        public static int Pointer(delegate*<int, int> target) => target(1);

        public static byte[] Bytes() => new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 };

        public static void Generic(List<string> list)
        {
            list.Add("x");
            Array.Empty<Dictionary<string, int[,]>>();
        }

        public static void Caught()
        {
            try
            {
                Renamed(1);
            }
            catch (IOException)
            {
                Environment.Exit(3);
            }
        }
    }
}
