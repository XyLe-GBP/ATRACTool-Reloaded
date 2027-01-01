using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ATRACTool_Reloaded;

internal sealed record LocalPlaylistEntry(bool IsFolder, string Path);
internal sealed record PlaylistExpansion(string[] Files, string[] Errors, string[] SkippedFiles);

// UTF-8, one explicit folder/file entry per line. No shell, URLs, or implicit recursive traversal.
internal sealed class LocalPlaylist
{
    internal const string Header = "ATRACTOOL_PLAYLIST\t1";
    internal const int MaxEntries = 10000, MaxBytes = 1024 * 1024;
    internal static readonly string[] AudioExtensions = [".aea", ".oma", ".dsf", ".dff", ".wav", ".flac"];
    public List<LocalPlaylistEntry> Entries { get; } = [];
    public string BaseDirectory { get; private set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
    public string? FilePath { get; private set; }
    private string? savedHash;
    public LocalPlaylist Snapshot() { var copy = new LocalPlaylist { BaseDirectory = BaseDirectory }; copy.Entries.AddRange(Entries); return copy; }
    public static bool SupportedExtension(string path) => AudioExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    private static string Hash(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)); }
    public static string ResolvePath(string path, string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl) || path.StartsWith(@"\\") || path.StartsWith("//") ||
            path.Contains("://") || path.StartsWith(@"\?") ||
            (path.Contains(':') && !(path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/') && path.IndexOf(':', 2) < 0)))
            throw new InvalidDataException("ローカルのファイル／フォルダーパスを指定してください（URL・UNC・コマンドは使えません）。");
        return System.IO.Path.GetFullPath(path, baseDirectory);
    }
    public static LocalPlaylist Load(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException("プレイリストが大きすぎます（1 MiBまで）。");
        byte[] bytes = new byte[checked((int)stream.Length)]; stream.ReadExactly(bytes);
        string text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines[0] != Header) throw new InvalidDataException("未対応のプレイリスト形式／バージョンです。");
        var result = new LocalPlaylist { FilePath = path, BaseDirectory = System.IO.Path.GetDirectoryName(path)!, savedHash = Convert.ToHexString(SHA256.HashData(bytes)) };
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            if (lines[i].Length < 3 || lines[i][1] != '\t' || lines[i][0] is not ('F' or 'D'))
                throw new InvalidDataException($"{i + 1}行目: F<TAB>ファイル または D<TAB>フォルダーを指定してください。読み込みは中止しました。");
            string value = lines[i][2..]; ResolvePath(value, result.BaseDirectory);
            result.Entries.Add(new(lines[i][0] == 'D', value));
            if (result.Entries.Count > MaxEntries) throw new InvalidDataException("プレイリストの件数が多すぎます。");
        }
        return result;
    }
    public void Save(string path, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); path = System.IO.Path.GetFullPath(path);
        if (!System.IO.Path.GetExtension(path).Equals(".atplaylist", StringComparison.OrdinalIgnoreCase)) throw new IOException("拡張子 .atplaylist を使用してください。");
        if (Entries.Count > MaxEntries) throw new InvalidDataException("プレイリストの件数が多すぎます。");
        bool same = string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase);
        if (same && (!File.Exists(path) || Hash(path) != savedHash)) throw new IOException("このプレイリストは外部で変更されています。別名で保存してください。");
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("リンク先への上書きはできません。");
        string directory = System.IO.Path.GetDirectoryName(path)!;
        var saved = Entries.Select(e => new LocalPlaylistEntry(e.IsFolder,
            System.IO.Path.IsPathFullyQualified(e.Path) ? ResolvePath(e.Path, BaseDirectory) : System.IO.Path.GetRelativePath(directory, ResolvePath(e.Path, BaseDirectory)))).ToArray();
        string text = Header + "\n" + string.Concat(saved.Select(e => (e.IsFolder ? "D\t" : "F\t") + e.Path + "\n"));
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(text);
        if (bytes.Length > MaxBytes) throw new IOException("プレイリストが大きすぎます（1 MiBまで）。");
        string temporary = System.IO.Path.Combine(directory, ".playlist-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { output.Write(bytes); output.Flush(true); }
            token.ThrowIfCancellationRequested();
            if (same && Hash(path) != savedHash) throw new IOException("保存中に元ファイルが変更されました。別名で保存してください。");
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            FilePath = path; BaseDirectory = directory; savedHash = Convert.ToHexString(SHA256.HashData(bytes));
            Entries.Clear(); Entries.AddRange(saved);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public PlaylistExpansion Expand(CancellationToken token)
    {
        var files = new List<string>(); var errors = new List<string>(); var skipped = new List<string>();
        foreach (var entry in Entries)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                string path = ResolvePath(entry.Path, BaseDirectory);
                if (!entry.IsFolder)
                {
                    if (AudioInputFiles.IsAudioPath(path)) files.Add(path); else skipped.Add(path);
                }
                else
                {
                    var children = new List<string>();
                    foreach (string child in Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly))
                    {
                        token.ThrowIfCancellationRequested();
                        // Retain unsupported audio for the all-or-nothing playback preflight.
                        if (AudioInputFiles.IsAudioPath(child)) children.Add(child); else skipped.Add(child);
                        if (children.Count + files.Count > MaxEntries) throw new InvalidDataException("再生対象は10000曲までです。");
                    }
                    children.Sort(StringComparer.OrdinalIgnoreCase); files.AddRange(children);
                    if (children.Count == 0) errors.Add("対応する音声がありません: " + path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(entry.Path + ": " + ex.Message); }
            if (files.Count > MaxEntries) throw new InvalidDataException("再生対象は10000曲までです。");
        }
        return new(files.ToArray(), errors.ToArray(), skipped.ToArray());
    }
}
