using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ATRACTool_Reloaded;

public partial class FormProgress
{
    private bool systemSessionEnding;

    private void RestrictWindowControls()
    {
        HwndSource? source = null;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            source = HwndSource.FromHwnd(hwnd);
            source?.AddHook(FilterWindowCommand);
            // Remove the system-menu style to hide the close button, not just disable it.
            // Keep the native caption and sizing border for moving/resizing.
            SetWindowLong(hwnd, -16, GetWindowLong(hwnd, -16) & ~0x000B0000);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0037);
        };
        Closed += (_, _) =>
        {
            if (source is { IsDisposed: false }) source.RemoveHook(FilterWindowCommand);
            source = null;
        };
    }

    private IntPtr FilterWindowCommand(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0011) systemSessionEnding = true; // WM_QUERYENDSESSION
        if (message == 0x0016) // WM_ENDSESSION (also sent when shutdown is cancelled)
        {
            systemSessionEnding = wParam != IntPtr.Zero;
            if (systemSessionEnding) RequestCancellation(false);
        }
        long command = wParam.ToInt64() & 0xFFF0;
        if ((message == 0x0112 && (command == 0xF020 || command == 0xF030 || command == 0xF060)) ||
            (message == 0x00A3 && wParam.ToInt64() == 2))
            handled = true; // System menu/keyboard commands and title-bar double click.
        return IntPtr.Zero;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
