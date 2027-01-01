using System.IO;

namespace ATRACTool_Reloaded;

internal enum InputOpenRoute { Legacy, AskPlaylist, Playlist }

// Plan the complete selection without changing the currently loaded files.
internal sealed record InputOpenSelection(string[] Files, InputOpenRoute Route, string? FolderRoot)
{
    public string[] SkippedFiles { get; init; } = [];
    private static readonly HashSet<string> Portable = new(StringComparer.OrdinalIgnoreCase) { ".aea", ".oma", ".dsf", ".dff" };
    private static readonly HashSet<string> ConsoleFormats = new(StringComparer.OrdinalIgnoreCase) { ".at3", ".at9", ".nus3bank", ".nub2" };

    public static InputOpenSelection Create(IEnumerable<string> paths)
    {
        string[] inputs = paths.Select(Path.GetFullPath).ToArray();
        var files = new List<string>();
        var skipped = new List<string>();
        foreach (string input in inputs)
        {
            if (Directory.Exists(input))
            {
                // Direct files and folder members use the same classification and exclusion notice.
                foreach (string file in Directory.EnumerateFiles(input, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                    if (AudioInputFiles.IsAudioPath(file)) files.Add(file); else skipped.Add(file);
            }
            else if (File.Exists(input))
            {
                if (AudioInputFiles.IsAudioPath(input)) files.Add(input); else skipped.Add(input);
            }
            else throw new FileNotFoundException("ファイルまたはフォルダーが見つかりません: " + input, input);
        }
        if (files.Count == 0) throw new InvalidDataException("読み込める音声ファイルがありません。\n読み込み対象外:\n" + string.Join("\n", skipped));
        string[] unsupported = files.Where(path => !Common.Utils.IsSupportedInputPath(path)).ToArray();
        if (unsupported.Length != 0)
            throw new NotSupportedException("未対応のファイルが含まれています。選択全体の読み込みを中止しました。\n" + string.Join("\n", unsupported));

        string[] extensions = files.Select(path => Path.GetExtension(path)).ToArray();
        InputOpenRoute route;
        if (extensions.Any(Portable.Contains))
        {
            if (!files.All(LocalPlaylist.SupportedExtension))
                throw new NotSupportedException("AEA / DSD / Walkman OMA と一緒に開けるのは、AEA / DSF / DFF / OMA / WAV / FLAC です。AT3 / AT9 / NUS3BANK / NUB2 やその他の形式は別に開いてください。選択全体の読み込みを中止しました。");
            route = InputOpenRoute.Playlist;
        }
        else if (extensions.Any(ConsoleFormats.Contains))
        {
            if (extensions.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
                throw new NotSupportedException("AT3 / AT9 / NUS3BANK / NUB2 は他の形式と一緒に開けません。同じ形式だけを選択してください。選択全体の読み込みを中止しました。");
            route = InputOpenRoute.Legacy;
        }
        else route = skipped.Count == 0 && extensions.All(ext => ext.Equals(".wav", StringComparison.OrdinalIgnoreCase) || ext.Equals(".flac", StringComparison.OrdinalIgnoreCase))
            ? InputOpenRoute.AskPlaylist : InputOpenRoute.Legacy;

        return new(files.ToArray(), route, inputs.Length == 1 && Directory.Exists(inputs[0]) ? inputs[0] : null) { SkippedFiles = skipped.ToArray() };
    }

    internal bool RequiresPortableConfirmation(bool skipConfirmation) => !skipConfirmation && Route == InputOpenRoute.Playlist &&
        Files.Any(path => Path.GetExtension(path).Equals(".aea", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".oma", StringComparison.OrdinalIgnoreCase));

    // Resolve the decision before FormMain changes any loaded-file or playback state.
    // A portable-only route has no legacy playback fallback; No and Cancel both abort.
    internal bool? ChoosePlaylist(bool explicitPlaylist, bool skipConfirmation, Func<bool, bool?> confirm)
    {
        bool playlist = explicitPlaylist || Route == InputOpenRoute.Playlist;
        if (playlist) ValidatePlaylist();
        if (!explicitPlaylist && RequiresPortableConfirmation(skipConfirmation) && confirm(true) != true) return null;
        if (!explicitPlaylist && Route == InputOpenRoute.AskPlaylist)
        {
            bool? choice = confirm(false);
            if (choice is null) return null;
            playlist = choice.Value;
            if (playlist) ValidatePlaylist();
        }
        if (!playlist) ValidateLegacy();
        return playlist;
    }

    public void ValidatePlaylist() => ValidatePlaylistFiles(Files);

    internal static void ValidatePlaylistFiles(IEnumerable<string> files, CancellationToken token = default)
    {
        foreach (string file in files)
        {
            token.ThrowIfCancellationRequested();
            InspectPlaylistFile(file);
        }
    }

    internal static (string Path, PlaylistAudioInfo Info) InspectPlaylistFile(string file)
    {
        try
        {
            string resolved = LocalPlaylist.ResolvePath(file, AppContext.BaseDirectory);
            return (resolved, PlaylistAudio.Identify(resolved));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException)
        { throw new InvalidDataException("プレイリストで開けないファイルがあります。選択全体の読み込みを中止しました。\n" + file + "\n" + ex.Message, ex); }
    }

    public void ValidateLegacy()
    {
        foreach (string file in Files)
            if (new FileInfo(file).Length >= uint.MaxValue)
                throw new NotSupportedException("既存の変換・再生モードでは 4 GiB 未満のファイルを使用してください。\n" + file);
    }
}
