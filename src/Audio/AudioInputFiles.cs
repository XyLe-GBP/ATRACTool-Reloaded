using System.IO;

namespace ATRACTool_Reloaded;

internal static class AudioInputFiles
{
    // Keep recognized but unsupported audio in the selection so it is rejected,
    // rather than treating it as an image/text sidecar and silently dropping it.
    private static readonly HashSet<string> OtherAudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".aif", ".aifc", ".ape", ".wv", ".tta", ".tak", ".mp1", ".mp2",
        ".m4b", ".m4p", ".mp4", ".mka", ".oga", ".spx", ".amr", ".au", ".snd", ".caf",
        ".ac3", ".eac3", ".dts", ".pcm", ".raw", ".w64", ".rf64",
        ".adx", ".hca", ".idsp", ".brstm", ".bcstm", ".bfstm", ".wem", ".vag", ".xma", ".xwma",
        ".omg", ".kdr", ".aa3"
    };

    public static bool IsAudioPath(string path) => Common.Utils.IsSupportedInputPath(path) || OtherAudioExtensions.Contains(Path.GetExtension(path));
}
