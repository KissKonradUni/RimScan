// Turns bytes into code.
using System.Reflection;

namespace Loader;

public static class FromBytes
{
    public static Assembly Load(byte[] bytes) => Assembly.Load(bytes);

    public static Assembly ByName(string name) => Assembly.Load(name);
}
