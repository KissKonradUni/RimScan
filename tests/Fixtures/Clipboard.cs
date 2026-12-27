// Copies to the clipboard, like many tools do.
using System;
using System.Runtime.InteropServices;

namespace Clipboard;

public static class Copy
{
    [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr data);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
}
