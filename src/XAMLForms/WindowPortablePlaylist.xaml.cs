using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ATRACTool_Reloaded.ModernUI;
using NAudio.Wave;
using Forms = System.Windows.Forms;
using MessageBox = System.Windows.MessageBox;

namespace ATRACTool_Reloaded;

internal sealed class PortablePlaylistTrack : INotifyPropertyChanged
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Source { get; }
    public PlaylistAudioInfo? Info { get; }
    public PortableAtracInfo? Format => Info?.Atrac;
    public string? Preview { get; set; }
    public string? Diagnostic { get; set; }
    private string status = "Ready / 待機";
    public string Status { get => status; set { status = value; Changed(); } }
    private string durationText = "--:--";
    public string DurationText { get => durationText; set { durationText = value; Changed(); } }
    public string Name => Path.GetFileName(Source);
    public string FormatName => Info?.Name ?? "Unsupported";
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    public PortablePlaylistTrack(string source, PlaylistAudioInfo info)
    {
        Source = source;
        Info = info;
        DurationText = WindowPortablePlaylist.FormatTime(WindowPortablePlaylist.GetDuration(info));
    }
}

// Construct and show on the existing WinForms/WPF STA. Only decoding and artwork IO run off-thread.
// The window owns its output, readers and cache; the editor document and FormLPC remain independent.
internal partial class WindowPortablePlaylist : Window, IDisposable
{
    private readonly ObservableCollection<PortablePlaylistTrack> tracks = [];
    private readonly List<string> skippedFiles = [];
    private readonly HashSet<string> knownPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly AudioWorkSession session = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim decoderGate = new(1, 1);
    private readonly HashSet<Task> requests = [];
    private readonly DispatcherTimer timer;
    private readonly Func<IWavePlayer>? playerFactory;
    private readonly PlaylistWindowPlacement windowPlacement;
    private VolumeWaveProvider16? volumeSource;
    private bool sessionSaved;
    private CancellationTokenSource? selection, artworkSelection;
    private PortablePlaylistTrack? pendingTrack;
    private IWavePlayer? output;
    private WaveFileReader? reader;
    private PortablePlaylistTrack? playingTrack;
    private TimeSpan? displayedDuration;
    private int generation, resourcesReleased;
    private bool closing, closeAllowed, initialized, disposed, closed;

    public WindowPortablePlaylist(IEnumerable<string>? initial = null, Func<IWavePlayer>? playerFactory = null, bool autoPlay = false, string? playlistFile = null, LocalPlaylist? playlist = null)
    {
        WpfBootstrap.Ensure();
        if (!WpfBootstrap.Dispatcher!.CheckAccess()) throw new InvalidOperationException("Create the playlist on the application UI thread.");
        this.playerFactory = playerFactory;
        previewCache = new PlaylistPreviewCache(session.DirectoryPath);
        InitializeComponent();
        windowPlacement = new PlaylistWindowPlacement(this);
        InitializeVolume();
        ModernWpfTheme.Apply(this);
        CustomBackground.Source = PlaylistAppearance.Current();
        Tracks.ItemsSource = tracks;
        Root.SizeChanged += (_, e) => UpdateResponsiveLayout(e.NewSize.Width);
        Seek.SeekRequested += (_, _) => SeekToPosition();
        timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => UpdateTimeline();
        Closing += OnClosing;
        Closed += (_, _) => { CustomBackground.Source = null; closed = true; Dispose(); };
        Loaded += (_, _) => {
            if (initialized || closing) return;
            initialized = true;
            TrackRequest(LoadInitialAsync(initial, playlistFile, playlist, autoPlay));
        };
    }

    // WindowInteropHelper associates the native WinForms owner without moving either UI to another thread.
    public bool? ShowDialog(Forms.IWin32Window owner)
    {
        Dispatcher.VerifyAccess();
        new WindowInteropHelper(this).Owner = owner.Handle;
        return base.ShowDialog();
    }
    private sealed class NativeOwner(IntPtr handle) : Forms.IWin32Window { public IntPtr Handle => handle; }
    private Forms.IWin32Window GetDialogOwner() => new NativeOwner(new WindowInteropHelper(this).EnsureHandle());
    internal static string FormatTime(TimeSpan? time)
    {
        if (time is null) return "--:--";
        long seconds = Math.Max(0, (long)time.Value.TotalSeconds);
        return seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}" : $"{seconds / 60}:{seconds % 60:00}";
    }
    public string[] SourcePaths => tracks.Select(track => track.Source).ToArray();
    internal void ReportSkippedFiles(IEnumerable<string> paths)
    {
        skippedFiles.AddRange(paths);
        SkippedFilesNotice.Visibility = skippedFiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SkippedFilesNotice.Content = $"対象外ファイル {skippedFiles.Count} 件を除外 — 詳細を表示";
    }
    private void AddTracks(IReadOnlyList<PortablePlaylistTrack> batch)
    {
        var duplicates = new List<string>();
        foreach (var track in batch)
        {
            if (closing) return;
            if (!knownPaths.Add(track.Source)) duplicates.Add(track.Source);
            tracks.Add(track);
        }
        ReportDuplicates(duplicates);
        TrackCount.Text = $"{tracks.Count} 曲";
        EmptyState.Visibility = tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ExportButton.IsEnabled = tracks.Count > 0;
    }
    private void AddSelectedPaths(IEnumerable<string> paths)
    {
        try {
            var selected = InputOpenSelection.Create(paths);
            AddTracks(InspectTracks(selected.Files, CancellationToken.None)!); ReportSkippedFiles(selected.SkippedFiles);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        { MessageBox.Show(this, ex.Message, "プレイリスト読み込み失敗", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private async Task LoadInitialAsync(IEnumerable<string>? initial, string? file, LocalPlaylist? playlist, bool autoPlay)
    {
        bool loaded = false;
        Actions.IsEnabled = Tracks.IsEnabled = AllowDrop = false;
        try {
            PlaylistExpansion? expanded = null;
            if (file is not null || playlist is not null)
            {
                var token = lifetime.Token;
                bool completed = await Task.Run(() => AudioWorkSession.TryComplete(
                    () => expanded = (playlist ?? LocalPlaylist.Load(file!)).Expand(token), token));
                if (!completed || closing) return;
            }
            string[] paths = expanded?.Files ?? initial?.ToArray() ?? [];
            if (closing) return;
            if (expanded is not null) ReportSkippedFiles(expanded.SkippedFiles);
            // Validate and read metadata in one background pass before adding any row.
            var batch = await Task.Run(() => InspectTracks(paths, lifetime.Token));
            if (batch is null || closing) return;
            foreach (var chunk in batch.Chunk(30))
            {
                if (closing) return;
                AddTracks(chunk);
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
            if (closing) return;
            string[] errors = expanded?.Errors ?? [];
            if (errors.Length > 0 || (tracks.Count == 0 && (file is not null || playlist is not null || initial is not null))) {
                Status.Text = tracks.Count + "曲 / 読み込みの問題: " + string.Join("; ", errors.Take(3));
                MessageBox.Show(this, tracks.Count == 0 ? "再生対象がありません。\n" + string.Join("\n", errors) : string.Join("\n", errors), "プレイリスト読み込み", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            loaded = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!closing) { Status.Text = ex.Message; MessageBox.Show(this, ex.Message, "プレイリスト読み込み失敗", MessageBoxButton.OK, MessageBoxImage.Error); } }
        finally { if (!closing) Actions.IsEnabled = Tracks.IsEnabled = AllowDrop = true; }
        if (loaded && autoPlay && !closing) Tracks.SelectedItem = tracks.FirstOrDefault(track => track.Info is not null);
    }
    private static PortablePlaylistTrack[]? InspectTracks(string[] paths, CancellationToken token)
    {
        var batch = new PortablePlaylistTrack[paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            if (token.IsCancellationRequested) return null;
            var (path, info) = InputOpenSelection.InspectPlaylistFile(paths[i]);
            batch[i] = new PortablePlaylistTrack(path, info);
        }
        return batch;
    }

    internal static TimeSpan? GetDuration(PlaylistAudioInfo? info)
        => info?.Seconds is double seconds && double.IsFinite(seconds) && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
            ? TimeSpan.FromSeconds(seconds) : null;

    private void TrackRequest(Task task) { requests.Add(task); _ = RemoveCompletedAsync(task); }
    private async Task RemoveCompletedAsync(Task task)
    {
        try { await task; }
        catch (Exception ex) { FormMain.DebugError("[Playlist task] " + ex); }
        finally { requests.Remove(task); }
    }
    private void RequestSelected()
    {
        if (closing || Tracks.SelectedItem is not PortablePlaylistTrack track) return;
        // The selected row already starts playback. Do not restart a pending decode on Play.
        if (ReferenceEquals(pendingTrack, track)) return;
        if (!automaticSelection) failedTracks.Clear();
        int version = ++generation;
        CancelSelection(); StopOutput();
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        selection = request; pendingTrack = track;
        BeginTrackPresentation(track, version);
        TrackRequest(SelectTrackAsync(track, version, request));
    }
    private async Task SelectTrackAsync(PortablePlaylistTrack track, int version, CancellationTokenSource request)
    {
        try {
            // Register the task before a dependency dialog can start a nested UI loop.
            await Dispatcher.Yield(DispatcherPriority.Normal);
            if (!IsCurrentSelection(version, request)) return;
            if (track.Info is null) throw new NotSupportedException(track.Status);
            SetStatus(track, "Decoding / 復号中");
            await decoderGate.WaitAsync(request.Token);
            try {
                if (track.Preview is null) {
                    if (!IsCurrentSelection(version, request)) return;
                    if (PlaylistAudio.RequiresFfmpeg(track.Source) && !FfmpegUi.EnsureAvailable(GetDialogOwner()))
                    {
                        if (IsCurrentSelection(version, request)) SetStatus(track, "Ready / 待機");
                        return;
                    }
                    if (!IsCurrentSelection(version, request)) return;
                    PreparePreviewSpace(track);
                    string preview = session.NewPath(".wav"); decodingPreview = preview; previewCache.Touch(preview);
                    try {
                        var result = await Task.Run(() => PlaylistAudio.TryDecodePreview(track.Source, preview, request.Token, message => FormMain.DebugInfo(message)));
                        if (!result.Completed || !IsCurrentSelection(version, request)) return;
                        track.Preview = preview;
                        track.Diagnostic = result.Diagnostic;
                    }
                    finally
                    {
                        if (track.Preview != preview) previewCache.TryRemove(preview);
                        decodingPreview = null;
                    }
                }
                else previewCache.Touch(track.Preview);
            }
            finally { decoderGate.Release(); }
            if (!IsCurrentSelection(version, request)) return;
            reader = new WaveFileReader(track.Preview!);
            volumeSource = new VolumeWaveProvider16(reader) { Volume = (float)(Math.Round(VolumeSlider.Value) / 100) };
            string? deviceNotice = null;
            output = playerFactory is null ? PlaylistPlayback.InitializeWithSource(reader, volumeSource, Common.Utils.GetString(PlaylistPlayback.DeviceKey), out deviceNotice) : playerFactory();
            IWavePlayer activeOutput = output;
            bool endHandled = false;
            output.PlaybackStopped += (_, stopped) => {
                if (closing || Dispatcher.HasShutdownStarted) return;
                _ = Dispatcher.BeginInvoke(new Action(() => {
                    if (closing || !ReferenceEquals(output, activeOutput) || version != generation) return;
                    SetStatus(track, stopped.Exception is null ? "Stopped / 停止" : "Error: " + stopped.Exception.Message);
                    if (stopped.Exception is not null && !endHandled) { endHandled = true; HandleTrackError(track, version, stopped.Exception); }
                    else if (!endHandled && reader is not null && reader.Position >= reader.Length)
                    { endHandled = true; AdvanceAfterNaturalEnd(); }
                    UpdateTimeline();
                }));
            };
            if (playerFactory is not null) output.Init(volumeSource);
            output.Play(); playingTrack = track;
            track.DurationText = FormatTime(reader.TotalTime); SetStatus(track, "Playing / 再生中");
            Status.Text = track.Source + (deviceNotice is null ? "" : "\n" + deviceNotice) + (track.Diagnostic is null ? "" : "\n" + track.Diagnostic);
            UpdateTimeline();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) {
            FormMain.DebugError($"[PortablePlaylist] {track.Source}: {ex}");
            if (!closing && version == generation && FfmpegUi.IsMissing(ex)) FfmpegUi.OfferDownload(GetDialogOwner());
            if (!closing && version == generation) HandleTrackError(track, version, ex);
        }
        finally { if (ReferenceEquals(selection, request)) { selection = null; pendingTrack = null; } request.Dispose(); if (!closing) TrimPreviews(); }
    }
    private bool IsCurrentSelection(int version, CancellationTokenSource request)
        => !closing && version == generation && !request.IsCancellationRequested;

    private void SetStatus(PortablePlaylistTrack track, string value)
    {
        track.Status = value;
        if (ReferenceEquals(Tracks.SelectedItem, track)) PlaybackStatus.Text = value;
    }
    private void CancelSelection()
    {
        var previous = selection; var previousTrack = pendingTrack;
        selection = null; pendingTrack = null; previous?.Cancel();
        if (previousTrack is not null) SetStatus(previousTrack, "Ready / 待機");
    }
    private void TogglePause()
    {
        if (closing || output is null) return;
        if (output.PlaybackState == PlaybackState.Playing) output.Pause();
        else if (output.PlaybackState == PlaybackState.Paused) output.Play();
        else return;
        if (playingTrack is not null)
            SetStatus(playingTrack, output.PlaybackState == PlaybackState.Paused ? "Paused / 一時停止" : "Playing / 再生中");
        UpdateTimeline();
    }
    private void Stop()
    {
        ++generation; failedTracks.Clear(); CancelSelection(); artworkSelection?.Cancel(); StopOutput(); Seek.SetPlaybackValue(0);
        if (Cover.Source is null) ArtworkMessage.Text = "ジャケットなし";
    }
    private void StopOutput()
    {
        IWavePlayer? previous = output; output = null;
        try { previous?.Stop(); }
        catch (Exception ex) { FormMain.DebugWarn("[PortablePlaylist] Stop: " + ex.Message); }
        finally {
            try { previous?.Dispose(); }
            catch (Exception ex) { FormMain.DebugWarn("[PortablePlaylist] Dispose output: " + ex.Message); }
            finally { reader?.Dispose(); reader = null; volumeSource = null; }
        }
        if (playingTrack is not null) SetStatus(playingTrack, "Ready / 待機");
        playingTrack = null; UpdateTimeline();
        TrimPreviews();
    }
    private void UpdateTimeline()
    {
        bool playing = !closing && output?.PlaybackState == PlaybackState.Playing;
        timer.IsEnabled = playing;
        PlayButton.Content = playing ? "一時停止" : "再生";
        Transport.IsEnabled = !closing && Tracks.SelectedItem is PortablePlaylistTrack;
        if (reader is null) { Seek.IsEnabled = false; Seek.SetPlaybackValue(0); ElapsedTime.Text = "0:00"; TotalTime.Text = FormatTime(displayedDuration); return; }
        TimeSpan duration = reader.TotalTime, current = reader.CurrentTime;
        displayedDuration = duration; Seek.IsEnabled = !closing && duration > TimeSpan.Zero;
        if (!Seek.IsDragging && Seek.IsEnabled) Seek.SetPlaybackValue(Seek.Maximum * Math.Clamp(current.TotalSeconds / duration.TotalSeconds, 0, 1));
        ElapsedTime.Text = FormatTime(current); TotalTime.Text = FormatTime(duration);
    }
    private void SeekToPosition()
    {
        if (closing || reader is null || reader.TotalTime <= TimeSpan.Zero) return;
        reader.CurrentTime = TimeSpan.FromSeconds(reader.TotalTime.TotalSeconds * Seek.Value / Seek.Maximum);
        UpdateTimeline();
    }
    private void BeginTrackPresentation(PortablePlaylistTrack track, int version)
    {
        artworkSelection?.Cancel(); ReplaceArtwork(null);
        TrackTitle.Text = track.Name; TrackFormat.Text = track.FormatName; PlaybackStatus.Text = track.Status;
        displayedDuration = GetDuration(track.Info);
        UpdateTimeline(); ArtworkMessage.Text = "ジャケットを読み込み中…";
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); artworkSelection = request;
        TrackRequest(LoadArtworkAsync(track.Source, version, request));
    }
    private void ReplaceArtwork(BitmapSource? image)
    {
        Cover.Source = image; CoverPlaceholder.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed; ArtworkMessage.Text = "ジャケットなし";
    }
    private async Task LoadArtworkAsync(string path, int version, CancellationTokenSource request)
    {
        try {
            BitmapSource? image = await Task.Run(() => {
                BitmapSource? decoded = null;
                AudioWorkSession.TryComplete(() =>
                {
                    using var bitmap = PlaylistArtwork.Load(path, request.Token);
                    if (bitmap is null || request.IsCancellationRequested) return;
                    using var stream = new MemoryStream(); bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png); stream.Position = 0;
                    var result = new BitmapImage(); result.BeginInit(); result.CacheOption = BitmapCacheOption.OnLoad; result.StreamSource = stream; result.EndInit(); result.Freeze();
                    decoded = result;
                }, request.Token);
                return decoded;
            });
            if (!closing && version == generation && !request.IsCancellationRequested) ReplaceArtwork(image);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!closing && version == generation) ReplaceArtwork(null); FormMain.DebugWarn("[Playlist artwork] " + ex.Message); }
        finally { if (ReferenceEquals(artworkSelection, request)) artworkSelection = null; request.Dispose(); }
    }
    private void InitializeVolume()
    {
        string name = PlaylistPlayback.Text("プレイリストの音量", "Playlist volume", "播放列表音量");
        VolumeHeading.Text = PlaylistPlayback.Text("音量", "Volume", "音量");
        VolumeSlider.ToolTip = PlaylistPlayback.Text("0% は無音、100% は元の音量。矢印キーでも調整できます。", "0% is silence; 100% is the original level. Arrow keys also adjust volume.", "0% 为静音，100% 为原始音量。也可使用方向键调整。");
        System.Windows.Automation.AutomationProperties.SetName(VolumeSlider, name);
        System.Windows.Automation.AutomationProperties.SetHelpText(VolumeSlider, (string)VolumeSlider.ToolTip);
        VolumeSlider.Value = PlaylistSessionSettings.StartingVolume();
        UpdateVolume();
        VolumeSlider.ValueChanged += (_, _) => UpdateVolume();
    }
    private void UpdateVolume()
    {
        int percent = (int)Math.Round(VolumeSlider.Value);
        VolumeValue.Text = percent.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        if (volumeSource is not null) volumeSource.Volume = percent / 100f;
    }
    private void SaveSessionState()
    {
        if (sessionSaved || !windowPlacement.Presented) return;
        sessionSaved = true;
        try { PlaylistSessionSettings.SaveSession((int)Math.Round(VolumeSlider.Value), windowPlacement.Snapshot()); }
        catch (Exception ex) { FormMain.DebugWarn("[Playlist session save] " + ex.Message); }
    }
    private void AdvanceAfterNaturalEnd()
    {
        failedTracks.Clear(); // A full successful track ends a consecutive failure chain.
        int next = PlaylistPlayback.NextAfterEnd(Tracks.SelectedIndex, tracks.Count, Common.Utils.GetBool(PlaylistPlayback.RepeatKey, false));
        if (next >= 0) SelectAutomatically(next);
    }
    private void MoveSelection(int direction)
    {
        int index = Tracks.SelectedIndex < 0 ? (direction > 0 ? -1 : tracks.Count) : Tracks.SelectedIndex;
        index += direction;
        if (index < 0 || index >= tracks.Count) return;
        Tracks.SelectedIndex = index; Tracks.ScrollIntoView(tracks[index]);
    }
    private void ExportWave()
    {
        string[] sources = SourcePaths; if (sources.Length == 0 || closing) return;
        using var picker = new Forms.FolderBrowserDialog { Description = "全行をWAVへ書き出すフォルダー", UseDescriptionForTitle = true };
        if (picker.ShowDialog(GetDialogOwner()) != Forms.DialogResult.OK) return;
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] destinations = sources.Select(source => {
            string stem = Path.Combine(picker.SelectedPath, Path.GetFileNameWithoutExtension(source)); string target = stem + ".wav";
            for (int i = 2; File.Exists(target) || Directory.Exists(target) || reserved.Contains(target); i++) target = stem + $" ({i}).wav";
            reserved.Add(target); return target;
        }).ToArray();
        using var export = new FormPortableWaveExport(sources, destinations); export.ShowDialog(GetDialogOwner());
    }
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closeAllowed) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; Root.IsEnabled = false; timer.Stop(); Stop(); lifetime.Cancel(); SaveSessionState();
        try {
            await Task.Yield(); // Finish the cancelled Closing event before trying Close again.
            try { await Task.WhenAll(requests.ToArray()); }
            finally { ReleaseResources(); }
        }
        catch (Exception ex) { FormMain.DebugError("[Playlist cleanup] " + ex); MessageBox.Show(this, "Temporary-file cleanup failed: " + ex.Message); }
        finally { ReplaceArtwork(null); closeAllowed = true; Close(); }
    }
    private void ReleaseResources()
    {
        if (Interlocked.Exchange(ref resourcesReleased, 1) != 0) return;
        try { session.Dispose(); } finally { timer.Stop(); lifetime.Dispose(); decoderGate.Dispose(); }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        if (Volatile.Read(ref resourcesReleased) != 0) return;
        closing = true; timer.Stop(); Stop(); lifetime.Cancel(); ReplaceArtwork(null); SaveSessionState();
        // Also cover a failed ShowDialog or native owner shutdown; do not delete the cache while a decoder owns it.
        _ = FinishDisposeAsync();
    }
    private async Task FinishDisposeAsync()
    {
        try { await Task.WhenAll(requests.ToArray()); }
        catch (Exception ex) { FormMain.DebugWarn("[Playlist dispose] " + ex); }
        finally {
            try { ReleaseResources(); }
            catch (Exception ex) { FormMain.DebugWarn("[Playlist dispose] " + ex); }
            // An unshown window is still registered with Application.Windows.
            if (!closed) { closeAllowed = true; Close(); }
        }
    }
    private void Tracks_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tracks)) return;
        if (Tracks.SelectedItem is PortablePlaylistTrack) RequestSelected();
        else UpdateTimeline();
    }
    private void Add_Click(object sender, RoutedEventArgs e) { var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = PlaylistAudio.Filter }; if (picker.ShowDialog(this) == true) AddSelectedPaths(picker.FileNames); }
    private void Play_Click(object sender, RoutedEventArgs e) { if (output?.PlaybackState is PlaybackState.Playing or PlaybackState.Paused) TogglePause(); else RequestSelected(); }
    private void Stop_Click(object sender, RoutedEventArgs e) => Stop();
    private void Previous_Click(object sender, RoutedEventArgs e) => MoveSelection(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => MoveSelection(1);
    private void Export_Click(object sender, RoutedEventArgs e) => ExportWave();
    private void SkippedFiles_Click(object sender, RoutedEventArgs e) => MessageBox.Show(this, string.Join(Environment.NewLine, skippedFiles), "読み込み対象外ファイル", MessageBoxButton.OK, MessageBoxImage.Information);
    private void Window_DragOver(object sender, System.Windows.DragEventArgs e) { e.Effects = !closing && AllowDrop && e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None; e.Handled = true; }
    private void Window_Drop(object sender, System.Windows.DragEventArgs e) { e.Handled = true; if (!closing && AllowDrop && e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] paths) AddSelectedPaths(paths); }
    private void UpdateResponsiveLayout(double width)
    {
        bool compact = width < 860;
        ArtworkColumn.Width = new GridLength(compact ? 196 : 264);
        ContentGap.Width = new GridLength(compact ? 16 : 20);
        FormatColumn.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        TrackStatusColumn.Width = new DataGridLength(compact ? 100 : 110);
    }
    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (closing || Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
        if (HandleTransportShortcut(e.Key, Keyboard.Modifiers)) e.Handled = true;
        else if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Space &&
                 Keyboard.FocusedElement is not System.Windows.Controls.Primitives.ButtonBase && Keyboard.FocusedElement is not Slider)
        { Play_Click(sender, e); e.Handled = true; }
    }
    private bool HandleTransportShortcut(Key key, ModifierKeys modifiers)
    {
        if (closing) return false;
        if (modifiers == ModifierKeys.Control)
        {
            if (key == Key.Left) { MoveSelection(-1); return true; }
            if (key == Key.Right) { MoveSelection(1); return true; }
            if (key == Key.OemPeriod) { Stop(); return true; }
        }
        return false;
    }
}
