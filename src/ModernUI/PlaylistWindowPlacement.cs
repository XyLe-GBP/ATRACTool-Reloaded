using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using static ATRACTool_Reloaded.Common;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace ATRACTool_Reloaded;

internal sealed record PlaylistWindowLayout(int Version, string Monitor, double Width, double Height, double Horizontal, double Vertical, bool Maximized)
{
    // Size is in DIPs; position is relative to the monitor work area. Never save
    // the -32000 coordinates used by minimized native windows.
    internal bool IsValid => Version == 1 && Monitor is not null && Monitor.Length <= 256 &&
        double.IsFinite(Width) && Width is >= 100 and <= 20000 && double.IsFinite(Height) && Height is >= 100 and <= 20000 &&
        double.IsFinite(Horizontal) && Horizontal is >= 0 and <= 1 && double.IsFinite(Vertical) && Vertical is >= 0 and <= 1;
    internal string Serialize() => JsonSerializer.Serialize(this);
    internal static PlaylistWindowLayout? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 4096) return null;
        try { var result = JsonSerializer.Deserialize<PlaylistWindowLayout>(json, new JsonSerializerOptions { MaxDepth = 4 }); return result?.IsValid == true ? result : null; }
        catch (JsonException) { return null; }
    }

    internal static PlaylistWindowLayout Capture(Rectangle bounds, Rectangle work, string monitor, double dpi, bool maximized)
    {
        double scale = SafeDpi(dpi) / 96;
        return new(1, monitor, bounds.Width / scale, bounds.Height / scale,
            work.Width <= bounds.Width ? 0 : Math.Clamp((double)(bounds.Left - work.Left) / (work.Width - bounds.Width), 0, 1),
            work.Height <= bounds.Height ? 0 : Math.Clamp((double)(bounds.Top - work.Top) / (work.Height - bounds.Height), 0, 1), maximized);
    }

    internal Rectangle Resolve(Rectangle work, double dpi, double minWidth, double minHeight, bool sameMonitor)
    {
        if (!IsValid || work.Width <= 0 || work.Height <= 0) throw new ArgumentException("Invalid window layout or work area.");
        double scale = SafeDpi(dpi) / 96;
        int width = (int)Math.Clamp(Math.Round(Width * scale), Math.Min(work.Width, Math.Max(1, minWidth * scale)), work.Width);
        int height = (int)Math.Clamp(Math.Round(Height * scale), Math.Min(work.Height, Math.Max(1, minHeight * scale)), work.Height);
        int x = work.Left + (int)Math.Round((work.Width - width) * (sameMonitor ? Horizontal : .5));
        int y = work.Top + (int)Math.Round((work.Height - height) * (sameMonitor ? Vertical : .5));
        return new(x, y, width, height);
    }

    private static double SafeDpi(double dpi) => double.IsFinite(dpi) && dpi is >= 48 and <= 960 ? dpi : 96;
}

// All native coordinates are obtained on the owning UI thread using the app's
// existing DPI-awareness context. No process-wide DPI mode or monitor setting changes.
internal sealed class PlaylistWindowPlacement
{
    private readonly Window window;
    private PlaylistWindowLayout? normal;
    private WindowState lastVisibleState = WindowState.Normal;
    private bool restoring;
    private readonly double minWidth, minHeight;
    internal bool Presented { get; private set; }

    internal PlaylistWindowPlacement(Window window)
    {
        this.window = window; minWidth = window.MinWidth; minHeight = window.MinHeight;
        window.Loaded += (_, _) => { Presented = true; Restore(); CaptureNormal(); };
        window.LocationChanged += (_, _) => CaptureNormal();
        window.SizeChanged += (_, _) => CaptureNormal();
        window.StateChanged += (_, _) => { if (window.WindowState != WindowState.Minimized) lastVisibleState = window.WindowState; CaptureNormal(); };
    }

    internal PlaylistWindowLayout? Snapshot()
    {
        CaptureNormal();
        return normal is null ? null : normal with { Maximized = window.WindowState == WindowState.Maximized || window.WindowState == WindowState.Minimized && lastVisibleState == WindowState.Maximized };
    }

    private void CaptureNormal()
    {
        if (!Presented || restoring || window.WindowState != WindowState.Normal) return;
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || IsIconic(handle) || IsZoomed(handle) || !GetWindowRect(handle, out var rect)) return;
        if (rect.Right <= rect.Left || rect.Bottom <= rect.Top) return;
        try
        {
            var screen = Screen.FromHandle(handle);
            var candidate = PlaylistWindowLayout.Capture(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom), screen.WorkingArea, screen.DeviceName, WindowDpi(handle), false);
            if (candidate.IsValid) normal = candidate;
        }
        catch (Exception ex) { FormMain.DebugWarn("[Playlist window capture] " + ex.Message); }
    }

    private void Restore()
    {
        if (!Utils.GetBool(PlaylistSessionSettings.RememberPlacementKey, false)) return;
        var saved = PlaylistWindowLayout.Parse(Utils.GetString(PlaylistSessionSettings.PlacementKey));
        if (saved is null) return;
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        restoring = true;
        try
        {
            Screen? matched = Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, saved.Monitor, StringComparison.OrdinalIgnoreCase));
            var screen = matched ?? Screen.FromHandle(new WindowInteropHelper(window).Owner != IntPtr.Zero ? new WindowInteropHelper(window).Owner : handle);
            Rectangle work = screen.WorkingArea;
            if (work.Width <= 0 || work.Height <= 0) return;
            window.WindowState = WindowState.Normal;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            // Move first, then use this window's effective DPI. This also works if
            // a future application version enables per-monitor awareness.
            if (!SetWindowPos(handle, IntPtr.Zero, work.Left, work.Top, 0, 0, NoActivate | NoZOrder | NoSize)) throw new Win32Exception(Marshal.GetLastWin32Error());
            double dpi = WindowDpi(handle); double scale = dpi / 96d;
            Rectangle bounds = saved.Resolve(work, dpi, minWidth, minHeight, matched is not null);
            // A small work area must still leave the native title bar reachable.
            window.MinWidth = Math.Min(minWidth, work.Width / scale); window.MinHeight = Math.Min(minHeight, work.Height / scale);
            if (!SetWindowPos(handle, IntPtr.Zero, bounds.Left, bounds.Top, bounds.Width, bounds.Height, NoActivate | NoZOrder)) throw new Win32Exception(Marshal.GetLastWin32Error());
            normal = PlaylistWindowLayout.Capture(bounds, work, screen.DeviceName, dpi, false);
            if (saved.Maximized) window.WindowState = WindowState.Maximized;
            lastVisibleState = window.WindowState;
        }
        catch (Exception ex) { FormMain.DebugWarn("[Playlist window restore] " + ex.Message); }
        finally { restoring = false; }
    }

    private double WindowDpi(IntPtr handle)
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393))
        {
            uint dpi = GetDpiForWindow(handle);
            if (dpi != 0) return dpi;
        }
        return System.Windows.Media.VisualTreeHelper.GetDpi(window).PixelsPerInchX;
    }

    private const uint NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10;
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
