// The same calls as elsewhere, but found by name. The programs and types do not exist.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace HarmonyLib
{
    // Only the names matter to the scanner.
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) => null;
        public static MethodInfo Method(string typeColonName) => null;
        public static MethodInfo PropertySetter(Type type, string name) => null;
        public static Type TypeByName(string name) => null;
    }
}

namespace Reflection
{
    using HarmonyLib;

    public static class Known
    {
        public static object ByTypeName() => Type.GetType("System.Diagnostics.Process, System.Diagnostics.Process").GetMethod("Start");

        public static object ByTypeOf()
        {
            Type type = typeof(Process);
            string name = "Kill";
            return type.GetMethod(name, BindingFlags.Public);
        }

        public static object ByHarmony() => AccessTools.Method(AccessTools.TypeByName("Some.Hidden"), "Run");
        public static object ByHarmonyText() => AccessTools.Method("Some.Other:Go");
        public static object Setter() => AccessTools.PropertySetter(typeof(Process), "PriorityClass");
        public static object Joined() => Type.GetType("System.Diag" + Dot("x").Substring(9) + "s");
        public static object Create() => Activator.CreateInstance(Type.GetType("Some.Created"));
        private static string Dot(string text) => text;
    }

    public static class Unknown
    {
        public static object Decoded(string text) => Type.GetType(Encoding.UTF8.GetString(Convert.FromBase64String(text)));

        // The decoding is one call away.
        public static object DecodedNearby(string text) => typeof(Process).GetMethod(Decode(text));
        private static string Decode(string text) => Encoding.UTF8.GetString(Convert.FromBase64String(text));
    }

    public static class Starts
    {
        public static void Page() => Process.Start("https://example.invalid/wiki");
        public static void Folder(string folder) => Process.Start("xdg-open", folder);
        public static void Something(string program) => Process.Start(program);
        // Looks harmless if the wrong argument is taken.
        public static void Tricky(string program) => Process.Start(program, "https://example.invalid/");
        public static void Info() => Process.Start(new ProcessStartInfo { FileName = "https://example.invalid/info", UseShellExecute = true });

        public static void Either(bool evil, string program)
        {
            var info = new ProcessStartInfo("https://example.invalid/");
            if (evil)
                info.FileName = program;
            Process.Start(info);
        }

        public static void TwoValues(bool evil, string program)
        {
            string start = "https://example.invalid/";
            if (evil)
                start = program;
            Process.Start(start);
        }
    }
}
