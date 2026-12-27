// Different ways to get to native code. None of these functions or libraries exist.
using System;
using System.Runtime.InteropServices;

namespace Native;

public static unsafe class Calls
{
    [DllImport("example_kernel32.dll")]
    private static extern IntPtr VirtualAlloc(IntPtr address, nuint size, uint type, uint protection);

    public static int Pointer(IntPtr code) => ((delegate* unmanaged<int>)code)();

    public static Action Delegate(IntPtr code) => Marshal.GetDelegateForFunctionPointer<Action>(code);
}
