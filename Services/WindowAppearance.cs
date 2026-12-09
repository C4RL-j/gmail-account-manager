using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GoogleAccountManager.Services;

internal static class WindowAppearance
{
    public static void UseDarkTitleBar(Window window)
    {
        var enabled = 1;
        var handle = new WindowInteropHelper(window).Handle;
        if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
            _ = DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
