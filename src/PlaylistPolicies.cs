using System.Globalization;
using System.IO;

namespace ATRACTool_Reloaded;

internal static class PlaylistPolicies
{
    internal const string CacheKey = "Playlist_PreviewLimitMiB";
    internal const string ErrorKey = "Playlist_ErrorAction";
    internal const string DuplicateKey = "Playlist_NotifyDuplicates";
    internal const int MaximumMiB = 1048576;
    internal const long MiB = 1024 * 1024;
    internal static int LimitMiB(string? value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 0 and <= MaximumMiB ? n : 0;
    internal static long LimitBytes => LimitMiB(Common.Utils.GetString(CacheKey)) * MiB;
    internal static bool SkipErrors => Common.Utils.GetString(ErrorKey) == "Next";
    internal static bool NotifyDuplicates => Common.Utils.GetBool(DuplicateKey, true);
    internal static void Validate(Common.ConfigEntry entry)
    {
        string value = entry[CacheKey].Value;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n is < 0 or > MaximumMiB)
            throw new InvalidDataException("Invalid preview limit (0–1048576 MiB).");
        if (entry[ErrorKey].Value is not ("Stop" or "Next")) throw new InvalidDataException("Invalid playlist error action.");
    }

    // Output is normalized to PCM16. Decoding may also stage/copy PCM and, for
    // DSD, create 176400 Hz stereo float. This is a conservative preflight, not
    // a reservation: disk space can change while a decoder is running.
    internal static long RequiredSpace(PlaylistAudioInfo? info, string source)
    {
        double seconds = info?.Seconds ?? 0;
        if (!double.IsFinite(seconds) || seconds < 0) seconds = 0;
        double bytes = seconds * (44100d * 4 * 3 + (AtracPcmPipeline.IsDsd(source) ? 176400d * 8 : 0)) + 16 * MiB;
        return (long)Math.Min(bytes, long.MaxValue / 2d);
    }
}

// UI-thread owned. Only explicitly registered, direct-child WAVs belonging to
// this window's AudioWorkSession can be removed. Never traverses directories.
internal sealed class PlaylistPreviewCache(string directory)
{
    private readonly string root = Path.GetFullPath(directory);
    private readonly Dictionary<string, long> entries = new(StringComparer.OrdinalIgnoreCase);
    private long clock;
    internal void Touch(string path)
    {
        if (!Owns(path)) throw new InvalidOperationException("Preview is outside this session.");
        entries[path] = ++clock;
    }
    private bool Owns(string path) => string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), root, StringComparison.OrdinalIgnoreCase) &&
        Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase);
    internal long? AvailableSpace()
    {
        try { return new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { FormMain.DebugWarn("[Playlist cache space] " + ex.Message); return null; }
    }
    internal string[] Trim(long limit, IEnumerable<string> protectedPaths, long requiredFree = 0, Func<long?>? availableSpace = null)
    {
        if (limit <= 0) return []; // Preserve unlimited retention, including no space preflight.
        if (entries.Count == 0) return [];
        long total = 0;
        var sizes = new Dictionary<string, long>(entries.Count, StringComparer.OrdinalIgnoreCase);
        foreach (string path in entries.Keys)
        {
            try
            {
                var file = new FileInfo(path);
                long length = file.Exists ? file.Length : 0;
                sizes[path] = length;
                total = total > long.MaxValue - length ? long.MaxValue : total + length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { FormMain.DebugWarn("[Playlist cache size] " + ex.Message); }
        }
        bool NeedsSpace() => total > limit || (requiredFree > 0 &&
            (availableSpace ?? AvailableSpace)() is long free && free < requiredFree);
        if (!NeedsSpace()) return [];
        var protectedSet = new HashSet<string>(protectedPaths, StringComparer.OrdinalIgnoreCase);
        var removed = new List<string>();
        foreach (string path in entries.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToArray())
        {
            if (protectedSet.Contains(path) || !sizes.TryGetValue(path, out long size)) continue;
            if (!TryRemove(path)) continue;
            total -= size;
            removed.Add(path);
            if (!NeedsSpace()) break;
        }
        return removed.ToArray();
    }
    internal bool TryRemove(string path)
    {
        if (!Owns(path) || !entries.ContainsKey(path)) return false;
        try
        {
            // Refuse directory or link substitution, even inside our private cache.
            if (Directory.Exists(path) || (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) return false;
            File.Delete(path); entries.Remove(path); return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { FormMain.DebugWarn("[Playlist cache cleanup] " + ex.Message); return false; }
    }
}
