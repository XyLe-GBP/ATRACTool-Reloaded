using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

// A preset is data, not a replacement app.config. Unknown/internal settings in
// the current configuration survive imports. No image, audio or process is opened.
internal static partial class SettingsPresets
{
    internal const string Extension = ".atracpreset.json";
    private const int Limit = 1024 * 1024;
    internal static ConfigEntry Clone(ConfigEntry entry) => entry.Clone();

    internal static Dictionary<string, string> Values(ConfigEntry entry) =>
        entry.Children?.Where(e => Keys.Contains(e.Key)).ToDictionary(e => e.Key, e => e.Value ?? "", StringComparer.Ordinal) ?? new();

    internal static ConfigEntry Merge(ConfigEntry current, IReadOnlyDictionary<string, string> values)
    {
        var result = Clone(current);
        foreach (var (key, value) in values)
        {
            if (!Keys.Contains(key) || value is null || value.Length > 16384 || value.Any(char.IsControl))
                throw new InvalidDataException("Invalid preset setting: " + key);
            if (BooleanKeys.Contains(key) && !bool.TryParse(value, out _)) throw new InvalidDataException("Invalid boolean: " + key);
            result[key].Value = value;
        }
        if (!Utils.ValidateConfigValues(out string error, result)) throw new InvalidDataException(error);
        foreach (var mode in Enum.GetValues<AtracdencMode>()) AtracdencOptions.ParseOptions(result[AtracdencOptions.Key(mode)].Value ?? "", mode);
        if (PlaylistSessionSettings.ValidVolume(result[PlaylistSessionSettings.StartVolumeKey].Value, -1) < 0)
            throw new InvalidDataException("Invalid starting volume (0–100).");
        PlaylistPolicies.Validate(result);
        if (result["Theme_Mode"].Value is not ("Light" or "Dark")) throw new InvalidDataException("Invalid theme.");
        foreach (string key in new[] { "ATRAC3_LoopStart_Samples", "ATRAC3_LoopEnd_Samples", "ATRAC3_LoopTimes", "ATRAC9_LoopStart_Samples", "ATRAC9_LoopEnd_Samples", "ATRAC9_LoopTimes" })
            if (!string.IsNullOrEmpty(result[key].Value) && !uint.TryParse(result[key].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new InvalidDataException("Invalid sample/repeat value: " + key);
        CheckIndex(result, "ATRAC9_EncodeTypeIndex", 5); CheckIndex(result, "ATRAC9_NbandsIndex", 15); CheckIndex(result, "ATRAC9_IsbandIndex", 1); CheckIndex(result, "ConvertType", 6);
        ValidateCommand(result["ATRAC3_Params"].Value, "at3tool");
        ValidateCommand(result["ATRAC9_Params"].Value, "at9tool");
        ValidateCommand(result["Walkman_Params"].Value, "traconv");
        return result;
    }

    private static void CheckIndex(ConfigEntry entry, string key, int max)
    {
        string value = entry[key].Value;
        if (!string.IsNullOrEmpty(value) && (!int.TryParse(value, out int n) || n < 0 || n > max)) throw new InvalidDataException("Invalid selection: " + key);
    }

    internal static Dictionary<string, string> Read(string filename)
    {
        using var stream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > Limit) throw new InvalidDataException("Preset exceeds 1 MiB.");
        // Copy through a bound even if the file changes while it is open.
        using var buffer = new MemoryStream();
        byte[] block = new byte[4096]; int count;
        while ((count = stream.Read(block)) > 0) { if (buffer.Length + count > Limit) throw new InvalidDataException("Preset exceeds 1 MiB."); buffer.Write(block, 0, count); }
        using var document = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid preset document.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in root.EnumerateObject())
            if (!names.Add(prop.Name) || prop.Name is not ("format" or "version" or "settings")) throw new InvalidDataException("Invalid preset field: " + prop.Name);
        if (names.Count != 3 || root.GetProperty("format").GetString() != "ATRACTool.SettingsPreset" || !root.GetProperty("version").TryGetInt32(out int version) || version != 1)
            throw new InvalidDataException("Unsupported preset format or version.");
        var settings = root.GetProperty("settings");
        if (settings.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid settings object.");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in settings.EnumerateObject())
        {
            if (!Keys.Contains(property.Name) || property.Value.ValueKind != JsonValueKind.String || !values.TryAdd(property.Name, property.Value.GetString()!))
                throw new InvalidDataException("Unknown, duplicate or invalid setting: " + property.Name);
        }
        if (values.Count == 0) throw new InvalidDataException("The preset is empty.");
        return values;
    }

    internal static void Write(string filename, ConfigEntry settings)
    {
        string target = Path.GetFullPath(filename);
        if (!target.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || string.Equals(target, Path.GetFullPath(xmlpath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Save presets with the " + Extension + " extension.");
        var values = Values(settings);
        _ = Merge(settings, values);
        foreach (string date in new[] { "Walkman_Release", "Walkman_Import" })
            if (values.TryGetValue(date, out string? value) && !string.IsNullOrEmpty(value)) values[date] = DateTime.Parse(value, CultureInfo.CurrentCulture).ToString("O", CultureInfo.InvariantCulture);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { format = "ATRACTool.SettingsPreset", version = 1, settings = values }, new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > Limit) throw new InvalidDataException("Preset exceeds 1 MiB.");
        string temp = target + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { file.Write(bytes); file.Flush(true); }
            File.Move(temp, target, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static string? Commit(ConfigEntry candidate, string filename, bool backup)
    {
        ConfigEntry previous = Config.Entry;
        string? backupPath = null;
        if (backup && File.Exists(filename))
        {
            backupPath = filename + ".before-preset-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".bak";
            File.Copy(filename, backupPath, false);
        }
        try { Config.Entry = candidate; Config.Save(filename); }
        catch { Config.Entry = previous; throw; }
        if (backup)
        {
            // Match the conversion-settings dialog, including console/loop flags.
            // Persistence has already succeeded; a disposed preview cannot undo it.
            try { FormMain.RefreshConversionSettings(); }
            catch (Exception ex) { FormMain.DebugWarn("[Preset runtime refresh] " + ex.Message); }
        }
        return backupPath;
    }

    // Legacy tools accept editable command templates. Preserve supported options,
    // but never accept another executable, mode, or user-supplied input/output.
    private static void ValidateCommand(string command, string executable)
    {
        if (string.IsNullOrWhiteSpace(command)) return; // Existing default generation.
        string[] args = SplitCommand(command);
        bool walkman = executable == "traconv";
        string[] suffix = walkman ? ["--Output", "$OutFile", "$InFile"] : ["$InFile", "$OutFile"];
        if (args.Length < 2 + suffix.Length || args[0] != executable || args[1] != (walkman ? "--Convert" : "-e") || !args.TakeLast(suffix.Length).SequenceEqual(suffix))
            throw new InvalidDataException("Invalid command template: " + executable);
        int end = args.Length - suffix.Length;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allowedMetadata = new HashSet<string>(("--FileType --BitRate --Title --SortTitle --SubTitle --SortSubTitle --Artist --SortArtist --ArtistURL --Album --SortAlbum --AlbumArtist --SortAlbumArtist --Genre --Composer --Lyricist --TrackNumber --TotalTracks --Release --Import --Duration --MilliSecond --Lyrics --LyricsMode --LinerNotes --LinerNotesMode --Jacket --JacketMode").Split(' '), StringComparer.OrdinalIgnoreCase);
        for (int i = 2; i < end;)
        {
            string option = args[i++];
            if (!seen.Add(option)) throw new InvalidDataException("Repeated command option: " + option);
            if (walkman)
            {
                if (!allowedMetadata.Contains(option)) throw new InvalidDataException("Unsupported command option: " + option);
                int start = i;
                while (i < end && !args[i].StartsWith("--", StringComparison.Ordinal)) { if (args[i].Contains("$InFile") || args[i].Contains("$OutFile")) throw new InvalidDataException("Unexpected path placeholder."); i++; }
                if (start == i) throw new InvalidDataException("Missing command value: " + option);
                continue;
            }
            int arity = option switch {
                "-br" or "-repeat" => 1, "-loop" => 2, "-wholeloop" => 0,
                "-fs" or "-looplist" or "-gradmode" or "-nbands" or "-isband" when executable == "at9tool" => 1,
                "-supframeon" or "-supframeoff" or "-dual" or "-wband" or "-bex" or "-slc" when executable == "at9tool" => 0,
                _ => throw new InvalidDataException("Unsupported command option: " + option) };
            if (i + arity > end) throw new InvalidDataException("Missing command value: " + option);
            for (int n = 0; n < arity; n++)
            {
                string value = args[i++];
                if (option == "-looplist") { if (value.StartsWith('-') || value.Contains('$')) throw new InvalidDataException("Invalid loop list path."); }
                else if (!(option == "-isband" && value == "-1") && !uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new InvalidDataException("Invalid command number: " + option);
            }
        }
    }

    [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr CommandLineToArgvW(string command, out int count);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    private static string[] SplitCommand(string command)
    {
        IntPtr memory = CommandLineToArgvW(command, out int count);
        if (memory == IntPtr.Zero) throw new InvalidDataException("Invalid command line.");
        try { return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(memory, i * IntPtr.Size))!).ToArray(); }
        finally { LocalFree(memory); }
    }
}
