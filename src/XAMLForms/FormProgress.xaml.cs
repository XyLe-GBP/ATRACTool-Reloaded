using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Localization = ATRACTool_Reloaded.Localizable.Localization;
using ATRACTool_Reloaded.ModernUI;
using Forms = System.Windows.Forms;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

// The public name is retained for existing callers and localized FormProgress resources.
// This is a WPF Window; conversion algorithms remain in the other partial class.
public partial class FormProgress : Window, IDisposable, Forms.IWin32Window
{
    private readonly DispatcherTimer elapsedTimer;
    private readonly DispatcherTimer completionTimer;
    private readonly Stopwatch elapsed = new();
    private CancellationTokenSource? cancellation;
    private Task completion = Task.CompletedTask;
    private Func<IProgress<int>, CancellationToken, bool>? conversionOverride;
    private Func<CancellationToken, IProgress<string>, IProgress<int>, Task<string>>? ffmpegOperation;
    private Forms.Form? formsOwner;
    private Constants.ProcessType process;
    private int generation, total;
    private bool ffmpegMode, initialized, workRunning, closeRequested, closeAllowed, closed, disposed, modal, ownerCloseRequested;
    private string lastGenericLog = string.Empty;
    private ConcurrentQueue<string>? conversionMessages;
    public bool IsDisposed => disposed || closed;
    internal bool FfmpegReady { get; private set; }
    internal Task Completion => completion;
    IntPtr Forms.IWin32Window.Handle => new WindowInteropHelper(this).EnsureHandle();

    public FormProgress()
    {
        WpfBootstrap.Ensure();
        WpfBootstrap.Dispatcher!.VerifyAccess();
        InitializeComponent();
        RestrictWindowControls();
        ModernWpfTheme.Apply(this);
        var resources = new ResourceManager(typeof(FormProgress));
        Title = resources.GetString("$this.Text", CultureInfo.CurrentUICulture) ?? Localization.ProcessingCaption;
        label1.Text = resources.GetString("label1.Text", CultureInfo.CurrentUICulture) ?? Localization.ProcessingCaption;
        button_Abort.Content = resources.GetString("button_Abort.Text", CultureInfo.CurrentUICulture) ?? TextFor("中止", "Abort", "中止");
        Heading.Text = TextFor("進行状況", "Progress", "进度");
        LogHeading.Text = TextFor("処理ログ", "Operation log", "处理日志");
        label_Status.Text = resources.GetString("label_Status.Text", CultureInfo.CurrentUICulture) ?? Localization.InitializationCaption;
        Footer.Text = TextFor("処理が終わると自動的に閉じます。", "This window closes when the operation finishes.", "处理完成后自动关闭此窗口。");
        elapsedTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => RefreshActivity(), Dispatcher);
        elapsedTimer.Stop();
        completionTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        completionTimer.Tick += (_, _) => CloseAfterWork();
        Loaded += (_, _) => { if (!initialized && !IsDisposed) { initialized = true; if (!ffmpegMode) completion = RunConversionAsync(); } };
        Closing += OnClosing;
        Closed += OnClosed;
    }

    internal FormProgress(Func<IProgress<int>, CancellationToken, bool> operation) : this() => conversionOverride = operation;

    internal FormProgress(bool ffmpegDownload,
        Func<CancellationToken, IProgress<string>, IProgress<int>, Task<string>>? operation = null) : this()
    {
        ffmpegMode = ffmpegDownload;
        if (!ffmpegMode) return;
        ffmpegOperation = operation ?? FfmpegDependency.DownloadLatestWithProgressAsync;
        Title = TextFor("FFmpeg ダウンロード", "FFmpeg download", "下载 FFmpeg") + " — gyan.dev";
        Heading.Text = "FFmpeg";
        label1.Text = TextFor("gyan.dev の Windows x64 essentials (GPLv3) を取得・SHA-256 照合します。", "Download Windows x64 essentials (GPLv3) from gyan.dev and verify SHA-256.", "从 gyan.dev 下载 Windows x64 essentials (GPLv3) 并验证 SHA-256。");
        Footer.Text = TextFor("保存先: res/ffmpeg。開始するまで通信しません。", "Destination: res/ffmpeg. No connection until Start.", "保存位置: res/ffmpeg。点击开始前不会连接网络。");
        label_Status.Text = TextFor("待機中", "Ready", "就绪");
        StartButton.Visibility = Visibility.Visible;
        StartButton.Content = TextFor("開始 / 更新を確認", "Start / check updates", "开始 / 检查更新");
        button_Abort.Content = CloseText;
        try { AppendLog(TextFor("現在: ", "Current: ", "当前: ") + FfmpegDependency.Resolve()); }
        catch (Exception ex) { AppendLog(ex.Message); }
    }

    private static string TextFor(string ja, string en, string zh) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "ja" => ja, "zh" => zh, _ => en };
    private static string CloseText => TextFor("閉じる", "Close", "关闭");
    public bool? ShowDialog(Forms.IWin32Window owner)
    {
        Dispatcher.VerifyAccess();
        new WindowInteropHelper(this).Owner = owner.Handle;
        formsOwner = owner as Forms.Form;
        if (formsOwner is not null) formsOwner.FormClosing += OwnerClosing;
        modal = true;
        try { return base.ShowDialog(); }
        finally { modal = false; DetachOwner(); }
    }

    private void BeginWork()
    {
        workRunning = true; ++generation;
        cancellation = new CancellationTokenSource();
        elapsed.Restart(); elapsedTimer.Start(); completionTimer.Stop();
        StartButton.IsEnabled = false; button_Abort.IsEnabled = true;
        button_Abort.Content = TextFor("キャンセル", "Cancel", "取消");
        progressBar_MainProgress.Value = 0;
    }

    private IProgress<T> Reporter<T>(int version, Action<T> report) => new DispatcherProgress<T>(Dispatcher, value => {
        if (!IsDisposed && workRunning && version == generation) report(value);
    });
    private sealed class DispatcherProgress<T>(Dispatcher dispatcher, Action<T> report) : IProgress<T>
    {
        public void Report(T value)
        {
            if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
                _ = dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => report(value)));
        }
    }

    private async Task RunConversionAsync()
    {
        process = Generic.ProcessFlag;
        _formProgressInstance = this;
        Generic.Result = false;
        BeginWork(); Generic.cts = cancellation!;
        total = process == Constants.ProcessType.Update ? 100 : Math.Max(Generic.ProgressMax, 0);
        progressBar_MainProgress.Maximum = Math.Max(total, 1);
        progressBar_MainProgress.IsIndeterminate = total == 0 || process == Constants.ProcessType.Update;
        lastGenericLog = Generic.Log;
        var token = cancellation!.Token;
        var progress = Reporter<int>(generation, UpdateProgress);
        // The worker writes into a per-run bounded queue. Only the Dispatcher drains
        // it, including a final drain before completion invalidates UI callbacks.
        var messages = new ConcurrentQueue<string>();
        conversionMessages = messages;
        label_Status.Text = process == Constants.ProcessType.Encode
            ? (Generic.lpcreate ? "Editing with Loop Point Creator..." : "Encoding...") : Localization.ProcessingCaption;
        if (process == Constants.ProcessType.Update) { Title = Localization.ProcessingCaption; label1.Text = Localization.DownloadStatusCaption; label_Status.Text = Localization.InitializationCaption; }
        AppendLog(label_Status.Text);
        try
        {
            bool result = await Task.Run(() => {
                using var logScope = ConversionLog.Capture(value => {
                    messages.Enqueue(value.Length > 32768 ? value[^32768..] : value);
                    while (messages.Count > 256 && messages.TryDequeue(out _)) { }
                });
                return conversionOverride is not null ? conversionOverride(progress, token) : process switch {
                    Constants.ProcessType.Decode => Decode_DoWork(progress, token),
                    Constants.ProcessType.Encode => Encode_DoWork(progress, token),
                    Constants.ProcessType.Update => Download_DoWork(progress, token),
                    _ => false
                };
            }, token);
            // After a batch has published its files, a late Cancel cannot undo the moves.
            bool committed = result && process is Constants.ProcessType.AudioToWave or Constants.ProcessType.WaveToAudio;
            bool cancelled = token.IsCancellationRequested && !committed;
            Generic.Result = result && !cancelled;
            label_Status.Text = cancelled ? Localization.CancelledCaption : Generic.Result
                ? TextFor("完了しました。", "Completed.", "已完成。") : TextFor("処理を完了できませんでした。", "The operation did not complete.", "处理未完成。");
        }
        catch (OperationCanceledException) { Generic.Result = false; label_Status.Text = Localization.CancelledCaption; }
        catch (Exception ex)
        {
            CaptureConversionLog();
            Generic.Result = false; label_Status.Text = TextFor("処理に失敗しました。", "Operation failed.", "处理失败。"); AppendLog(ex.Message);
            FormMain.DebugError("[FormProgress] " + ex);
            if (!closeRequested && !disposed) {
                if (FfmpegUi.IsMissing(ex)) FfmpegUi.OfferDownload(this);
                else Forms.MessageBox.Show(this, ex.Message, Localization.MSGBoxErrorCaption, Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Error);
            }
        }
        finally
        {
            CaptureConversionLog(); conversionMessages = null; AppendLog(label_Status.Text);
            if (Generic.Result) { progressBar_MainProgress.Value = progressBar_MainProgress.Maximum; ProgressValue.Text = "100%"; }
            FinishWork();
            if (closeRequested || disposed) QueueClose(); else completionTimer.Start();
        }
    }

    private void UpdateProgress(int value)
    {
        if (!workRunning || cancellation?.IsCancellationRequested != false) return;
        if (process == Constants.ProcessType.Update) {
            total = 100; progressBar_MainProgress.Maximum = total;
            label_Status.Text = Generic.DownloadedStatus;
        }
        else {
            if (total < 1) total = Math.Max(1, Math.Max(Generic.ProgressMax, Math.Max(Generic.OpenFilePaths?.Length ?? 0, value)));
            progressBar_MainProgress.Maximum = total;
            label_Status.Text = string.Format(Localization.StatusCaption, Math.Clamp(value, 0, total), total);
        }
        progressBar_MainProgress.IsIndeterminate = false;
        progressBar_MainProgress.Value = Math.Clamp(value, 0, total);
        ProgressValue.Text = process == Constants.ProcessType.Update ? $"{progressBar_MainProgress.Value:0}%" : $"{progressBar_MainProgress.Value:0} / {total}";
        CaptureConversionLog();
    }

    private void Start_Click(object sender, RoutedEventArgs e) { if (!workRunning && !closeRequested && !IsDisposed) completion = StartFfmpegAsync(); }
    private async Task StartFfmpegAsync()
    {
        if (workRunning || closeRequested || IsDisposed) return;
        FfmpegReady = false; BeginWork();
        var token = cancellation!.Token;
        progressBar_MainProgress.Maximum = 100; progressBar_MainProgress.IsIndeterminate = true; ProgressValue.Text = "—";
        label_Status.Text = TextFor("取得を開始しています…", "Starting download…", "正在开始下载…");
        var messages = Reporter<string>(generation, value => {
            AppendLog(value); FormMain.DebugInfo(value);
            if (!token.IsCancellationRequested) label_Status.Text = value.Split('\n')[0];
        });
        var percent = Reporter<int>(generation, value => {
            if (token.IsCancellationRequested) return;
            progressBar_MainProgress.IsIndeterminate = false; progressBar_MainProgress.Value = Math.Clamp(value, 0, 100);
            ProgressValue.Text = $"{progressBar_MainProgress.Value:0}%";
        });
        try {
            await Task.Run(() => ffmpegOperation!(token, messages, percent), token);
            token.ThrowIfCancellationRequested();
            FfmpegReady = true; progressBar_MainProgress.Value = 100; ProgressValue.Text = "100%";
            label_Status.Text = TextFor("完了：閉じて操作を続けてください。", "Completed. Close to continue.", "已完成。请关闭窗口以继续。");
        }
        catch (OperationCanceledException) { label_Status.Text = TextFor("キャンセルしました。既存の FFmpeg は保持されています。", "Cancelled. Existing FFmpeg is preserved.", "已取消。保留现有 FFmpeg。"); }
        catch (Exception ex) { label_Status.Text = TextFor("取得に失敗しました。再試行できます。", "Download failed. You can retry.", "下载失败。可以重试。"); AppendLog(ex.Message); }
        finally { AppendLog(label_Status.Text); FinishWork(); if (closeRequested || disposed) QueueClose(); }
    }

    private void FinishWork()
    {
        workRunning = false; ++generation;
        elapsed.Stop(); RefreshActivity(); elapsedTimer.Stop();
        progressBar_MainProgress.IsIndeterminate = false;
        cancellation?.Dispose(); cancellation = null;
        StartButton.IsEnabled = true; button_Abort.IsEnabled = true; button_Abort.Content = CloseText;
    }
    private void RefreshActivity()
    {
        Elapsed.Text = elapsed.Elapsed.TotalHours >= 1 ? elapsed.Elapsed.ToString(@"h\:mm\:ss") : elapsed.Elapsed.ToString(@"m\:ss");
        if (!ffmpegMode && workRunning) CaptureConversionLog();
    }
    private void CaptureConversionLog()
    {
        StringBuilder? batch = null;
        for (int i = 0; i < 256 && conversionMessages?.TryDequeue(out string? message) == true; i++)
        {
            batch ??= new StringBuilder();
            batch.AppendLine(message);
            if (batch.Length > MaxLogChars) batch.Remove(0, batch.Length - MaxLogChars);
        }
        if (batch != null) AppendLogText(batch.ToString());
        string value = Generic.Log;
        if (!string.Equals(value, lastGenericLog, StringComparison.Ordinal)) { lastGenericLog = value; if (!string.IsNullOrWhiteSpace(value)) AppendLog(value); }
    }
    private const int MaxLogChars = 65536;
    private void AppendLog(string value)
        => AppendLogText((value.Length > 32768 ? value[^32768..] : value) + Environment.NewLine);

    private void AppendLogText(string incoming)
    {
        if (closed) return;
        bool follow = OperationLog.VerticalOffset >= OperationLog.ExtentHeight - OperationLog.ViewportHeight - 4;
        int keep = MaxLogChars - incoming.Length;
        string previous = OperationLog.Text;
        if (keep < previous.Length)
            OperationLog.Text = string.Concat(previous.AsSpan(previous.Length - keep), incoming);
        else
            OperationLog.AppendText(incoming);
        if (follow) OperationLog.ScrollToEnd();
    }
    private bool RequestCancellation(bool confirm)
    {
        if (!workRunning || cancellation is null) return true;
        if (cancellation.IsCancellationRequested) return true;
        if (confirm && !ffmpegMode && process == Constants.ProcessType.Update &&
            Forms.MessageBox.Show(this, Localization.DownloadAbortConfirmCaption, Localization.MSGBoxConfirmCaption,
                Forms.MessageBoxButtons.YesNo, Forms.MessageBoxIcon.Warning) != Forms.DialogResult.Yes) return false;
        cancellation.Cancel(); button_Abort.IsEnabled = false;
        label_Status.Text = TextFor("キャンセル中… 処理の終了を待っています。", "Cancelling… waiting for the operation to stop.", "正在取消… 等待处理停止。");
        AppendLog(label_Status.Text); return true;
    }
    private void Button_Abort_Click(object sender, RoutedEventArgs e) { if (workRunning) RequestCancellation(true); else CloseAfterWork(); }
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (systemSessionEnding) { RequestCancellation(false); return; }
        // Reject title-bar, taskbar and raw WM_CLOSE requests, including idle/error states.
        // CloseAfterWork and Dispose explicitly allow programmatic completion/cleanup.
        if (!closeAllowed) e.Cancel = true;
    }
    private void QueueClose() => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CloseAfterWork));
    private void CloseAfterWork()
    {
        if (closed || workRunning) return;
        completionTimer.Stop(); closeAllowed = true;
        if (modal) base.DialogResult = ffmpegMode ? FfmpegReady : Generic.Result;
        else Close();
    }
    private void OwnerClosing(object? sender, Forms.FormClosingEventArgs e)
    {
        if (e.CloseReason == Forms.CloseReason.WindowsShutDown)
        { systemSessionEnding = true; RequestCancellation(false); return; }
        if (workRunning) { e.Cancel = true; closeRequested = ownerCloseRequested = true; RequestCancellation(false); }
    }
    private void DetachOwner() { if (formsOwner is not null) formsOwner.FormClosing -= OwnerClosing; }
    private void OnClosed(object? sender, EventArgs e)
    {
        closed = disposed = true; ++generation;
        elapsedTimer.Stop(); completionTimer.Stop(); cancellation?.Dispose(); cancellation = null;
        if (ReferenceEquals(_formProgressInstance, this)) { _formProgressInstance = null!; Generic.ProcessFlag = Constants.ProcessType.None; }
        DetachOwner();
        if (ownerCloseRequested && formsOwner is { IsDisposed: false } owner)
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (!owner.IsDisposed) owner.Close(); }));
    }
    public void Dispose()
    {
        if (!Dispatcher.CheckAccess()) { _ = Dispatcher.BeginInvoke(new Action(Dispose)); return; }
        if (disposed) return;
        disposed = true; closeRequested = true;
        if (workRunning) RequestCancellation(false); else CloseAfterWork();
    }
    private static Forms.DialogResult ShowOwnedDialog(Func<Forms.Form> create)
    {
        var window = FormProgressInstance;
        return window.Dispatcher.Invoke(() => {
            if (window.IsDisposed || window.cancellation?.IsCancellationRequested == true) return Forms.DialogResult.Cancel;
            using var dialog = create(); return dialog.ShowDialog(window);
        });
    }
    private static void ShowConversionError(string message)
    {
        var window = FormProgressInstance;
        if (window is null) { Forms.MessageBox.Show(message, Localization.MSGBoxErrorCaption, Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Error); return; }
        window.Dispatcher.Invoke(() => {
            if (!window.IsDisposed && !window.closeRequested)
                Forms.MessageBox.Show(window, message, Localization.MSGBoxErrorCaption, Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Error);
        });
    }
    public string ExecuteDebugFunction(string functionName)
    {
        if (!FormMain.AreDebugFunctionsEnabled) return "Debug functions are disabled.";
        return (functionName ?? "status").Trim().ToLowerInvariant() switch {
            "" or "status" => $"FormProgress (WPF): process={process}, result={Generic.Result}, progress={progressBar_MainProgress.Value}/{progressBar_MainProgress.Maximum}, running={workRunning}, timer={completionTimer.IsEnabled}",
            "cancel" => DebugCancel(),
            _ => $"Unknown FormProgress debug function: {functionName}"
        };
    }
    private string DebugCancel() { RequestCancellation(false); return "FormProgress cancellation requested."; }
}
