using System.IO;
using System.Windows.Media.Imaging;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

internal static class PlaylistAppearance
{
    internal const string EnabledKey = "PlaylistBackgroundImage";
    internal const string PathKey = "PlaylistBackgroundImage_Path";

    internal static BitmapImage Load(string path)
    {
        // Decode into memory and close the file before returning. A bounded decode
        // keeps a desktop background from allocating its full camera resolution.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        int width = header.PixelWidth, height = header.PixelHeight;
        if (width < 1 || height < 1 || width > 32768 || height > 32768) throw new NotSupportedException("画像の縦横は 32768 ピクセル以下にしてください。");
        stream.Position = 0;
        var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height) bitmap.DecodePixelWidth = Math.Min(width,1920); else bitmap.DecodePixelHeight = Math.Min(height,1920);
        bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
        return bitmap;
    }

    internal static BitmapImage? Current()
    {
        if (!Utils.GetBool(EnabledKey, false)) return null;
        try { return Load(Utils.GetString(PathKey)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        { FormMain.DebugWarn("[Playlist] Background image unavailable: " + ex.Message); return null; }
    }
}
