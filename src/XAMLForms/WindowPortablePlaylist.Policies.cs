using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ATRACTool_Reloaded;

internal partial class WindowPortablePlaylist
{
    private readonly PlaylistPreviewCache previewCache;
    private readonly HashSet<Guid> failedTracks = [];
    private readonly List<string> duplicateFiles = [];
    private bool automaticSelection;
    private string? decodingPreview;

    private void TrimPreviews(long requiredFree = 0)
    {
        long limit = PlaylistPolicies.LimitBytes;
        if (limit <= 0) return;
        var protectedPaths = new[] { playingTrack?.Preview, decodingPreview }.OfType<string>();
        var removed = previewCache.Trim(limit, protectedPaths, requiredFree);
        if (removed.Length == 0) return;
        var removedPaths = new HashSet<string>(removed, StringComparer.OrdinalIgnoreCase);
        foreach (var track in tracks)
            if (track.Preview is string path && removedPaths.Contains(path)) track.Preview = null;
    }
    private void PreparePreviewSpace(PortablePlaylistTrack track)
    {
        if (PlaylistPolicies.LimitBytes <= 0) return;
        long required = PlaylistPolicies.RequiredSpace(track.Info, track.Source);
        TrimPreviews(required);
        if (previewCache.AvailableSpace() is long free && free < required)
            throw new IOException(PlaylistPlayback.Text("一時 WAV の復号に必要な空き容量が不足しています。", "Not enough free disk space to decode the temporary WAV.", "没有足够的可用磁盘空间来解码临时 WAV。"));
    }
    private void ReportDuplicates(IEnumerable<string> paths)
    {
        if (!PlaylistPolicies.NotifyDuplicates) return;
        duplicateFiles.AddRange(paths);
        if (duplicateFiles.Count == 0) return;
        DuplicateFilesNotice.Visibility = Visibility.Visible;
        DuplicateFilesNotice.Content = PlaylistPlayback.Text($"再追加 {duplicateFiles.Count} 件 — 詳細", $"{duplicateFiles.Count} duplicate additions — details", $"重复添加 {duplicateFiles.Count} 项 — 详情");
        DuplicateFilesNotice.ToolTip = PlaylistPlayback.Text("すべての追加を維持しています。同じ絶対パスの再追加です。", "All additions were kept. These paths were already in the list.", "已保留所有添加项。以下绝对路径已存在于列表中。");
    }
    private void Duplicates_Click(object sender, RoutedEventArgs e) => System.Windows.MessageBox.Show(this,
        PlaylistPlayback.Text("以下の再追加を維持しました:\n", "These duplicate additions were kept:\n", "已保留以下重复添加项：\n") + string.Join(Environment.NewLine, duplicateFiles),
        PlaylistPlayback.Text("同じファイルの再追加", "Duplicate file additions", "重复添加文件"), MessageBoxButton.OK, MessageBoxImage.Information);

    private void HandleTrackError(PortablePlaylistTrack track, int version, Exception error)
    {
        if (closing || version != generation) return;
        StopOutput(); SetStatus(track, "Error: " + error.Message); Status.Text = error.Message;
        if (!PlaylistPolicies.SkipErrors) return;
        failedTracks.Add(track.Id);
        // Queue rather than recurse. A Stop/manual selection/close invalidates this
        // generation before the dispatcher is allowed to start another track.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => {
            if (closing || version != generation || !PlaylistPolicies.SkipErrors) return;
            int current = tracks.IndexOf(track);
            bool repeat = Common.Utils.GetBool(PlaylistPlayback.RepeatKey, false);
            int next = -1;
            for (int offset = 1; offset <= tracks.Count; offset++)
            {
                int index = current + offset;
                if (index >= tracks.Count) { if (!repeat) break; index %= tracks.Count; }
                if (!failedTracks.Contains(tracks[index].Id)) { next = index; break; }
            }
            if (next < 0)
            {
                Status.Text = PlaylistPlayback.Text("エラー後に再生できる候補がなくなったため停止しました。", "Stopped: no untried tracks remain after errors.", "出错后没有尚未尝试的曲目，已停止。") + "\n" + error.Message;
                return;
            }
            SelectAutomatically(next);
        }));
    }
    private void SelectAutomatically(int index)
    {
        automaticSelection = true;
        try { if (index == Tracks.SelectedIndex) RequestSelected(); else Tracks.SelectedIndex = index; }
        finally { automaticSelection = false; }
        Tracks.ScrollIntoView(tracks[index]);
    }
}
