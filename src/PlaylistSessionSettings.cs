using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Serialization;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

internal static class PlaylistSessionSettings
{
    internal const string StartVolumeKey = "Playlist_StartVolume";
    internal const string RememberVolumeKey = "Playlist_RememberVolume";
    internal const string LastVolumeKey = "Playlist_LastVolume";
    internal const string RememberPlacementKey = "Playlist_RememberWindowPlacement";
    internal const string PlacementKey = "Playlist_WindowPlacement";

    internal static int ValidVolume(string? value, int fallback) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int volume) && volume is >= 0 and <= 100 ? volume : fallback;

    internal static int StartingVolume()
    {
        int initial = ValidVolume(Utils.GetString(StartVolumeKey), 100);
        return Utils.GetBool(RememberVolumeKey, false) ? ValidVolume(Utils.GetString(LastVolumeKey), initial) : initial;
    }

    // Store session state only at close. Read the latest valid file so unrelated
    // settings (including external edits) are never replaced by an older window.
    internal static void SaveSession(int volume, PlaylistWindowLayout? placement)
    {
        if (!Utils.GetBool(RememberVolumeKey, false) && !Utils.GetBool(RememberPlacementKey, false)) return;
        ConfigEntry candidate = ReadCurrent();
        bool Enabled(string key) => bool.TryParse(candidate.Children?.FirstOrDefault(e => e.Key == key)?.Value, out bool value) && value;
        bool changed = false;
        if (Enabled(RememberVolumeKey))
        {
            candidate[LastVolumeKey].Value = Math.Clamp(volume, 0, 100).ToString(CultureInfo.InvariantCulture);
            changed = true;
        }
        if (Enabled(RememberPlacementKey) && placement is not null && placement.IsValid)
        {
            candidate[PlacementKey].Value = placement.Serialize();
            changed = true;
        }
        if (changed) SettingsPresets.Commit(candidate, xmlpath, false);
    }

    private static ConfigEntry ReadCurrent()
    {
        if (!File.Exists(xmlpath)) return SettingsPresets.Clone(Config.Entry);
        using var stream = File.OpenRead(xmlpath);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024 });
        var candidate = (ConfigEntry)new XmlSerializer(typeof(ConfigEntry)).Deserialize(reader)!;
        if (!Utils.ValidateConfigValues(out string error, candidate)) throw new InvalidDataException(error);
        return candidate;
    }
}
