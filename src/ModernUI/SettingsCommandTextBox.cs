using System.Runtime.InteropServices;

namespace ATRACTool_Reloaded.ModernUI;

// A native multiline edit consumes wheel messages even when it has nothing to
// scroll. Let the containing settings page handle those messages at its edges.
internal sealed class SettingsCommandTextBox : TextBox
{
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A && (m.WParam.ToInt64() & 0x000C) == 0) // WM_MOUSEWHEEL, no Ctrl/Shift
        {
            int delta = unchecked((short)(m.WParam.ToInt64() >> 16));
            if (delta != 0 && !CanScrollText(delta))
            {
                for (Control? parent = Parent; parent is not null; parent = parent.Parent)
                {
                    if (parent is not ModernSettingsScroller scroller) continue;
                    scroller.ScrollWheel(delta);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
        }
        base.WndProc(ref m);
    }

    private bool CanScrollText(int delta)
    {
        var info = new ScrollInfo { Size = (uint)Marshal.SizeOf<ScrollInfo>(), Mask = 0x7 };
        if (!Multiline || !GetScrollInfo(Handle, 1, ref info)) return false;
        long last = Math.Max(info.Min, (long)info.Max - Math.Max(0L, (long)info.Page - 1));
        return delta > 0 ? info.Position > info.Min : info.Position < last;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo
    {
        public uint Size, Mask;
        public int Min, Max;
        public uint Page;
        public int Position, TrackPosition;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetScrollInfo(IntPtr hwnd, int bar, ref ScrollInfo info);
}
