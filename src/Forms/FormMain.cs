using ATRACTool_Reloaded.Localizable;
using ATRACTool_Reloaded.Properties;
using NAudio.Gui;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.ConstrainedExecution;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded
{
    public partial class FormMain : Form
    {
        #region NetworkCommon
        private static readonly HttpClientHandler handler = new()
        {
            UseProxy = false,
            UseCookies = false
        };
        private static readonly HttpClient appUpdatechecker = new(handler);
        #endregion
        FormLPC? FLPC;
        private const string NusSoundEncodingMethodCaption = "NUSound";
        private const string EncodePreviewCautionCaption = "Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
        private ToolStripMenuItem? nus3bankToolStripMenuItem;
        private ToolStripMenuItem? miniDiscToolStripMenuItem;
        private ToolStripMenuItem? miniDiscSpToolStripMenuItem;
        private ToolStripMenuItem? miniDiscLp2ToolStripMenuItem;
        private ToolStripMenuItem? miniDiscLp4ToolStripMenuItem;
        private string _decodeButtonBaseText = "Decode";
        private string _encodeButtonBaseText = "Encode";
        static WindowDebug? windowDebug;

        private volatile bool _isClosing = false;
        private int _closingCancelIssued = 0;
        private static readonly TimeSpan MinimumSplashDuration = TimeSpan.FromSeconds(2);
        private Task _startupTask = Task.CompletedTask;
        private bool _mainWindowHiddenForSplash = false;
        private double _opacityBeforeSplash = 1d;
        private bool _showInTaskbarBeforeSplash = true;

        private static readonly ConcurrentQueue<DebugLogEntry> _debugMsgQueue = new();
        private static readonly ManualResetEventSlim _debugReady = new(false);
        private const int MaxQueuedDebugMessages = 1000;

        public static void DebugInfo(string message) => EnqueueLog(DebugLogLevel.Info, message);
        public static void DebugWarn(string message) => EnqueueLog(DebugLogLevel.Warn, message);
        public static void DebugError(string message) => EnqueueLog(DebugLogLevel.Error, message);
        private static TimeSpan _lastCpuTime = TimeSpan.Zero;
        private static long _lastCpuTick = 0;


        private static FormMain _formMainInstance = null!;
        public static FormMain FormMainInstance
        {
            get
            {
                return _formMainInstance;
            }
            set
            {
                _formMainInstance = value;
            }
        }

        public bool Meta
        {
            get
            {
                SetMetaDatas();
                return true;
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string FPLabel
        {
            get
            {
                return label_Filepath.Text;
            }
            set
            {
                label_Filepath.Text = value;
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string FSLabel
        {
            get
            {
                return label_Sizetxt.Text;
            }
            set
            {
                label_Sizetxt.Text = value;
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public WindowDebug DebugWindowInst
        {
            get
            {
                if (windowDebug is not null)
                {
                    return windowDebug;
                }
                return null!;
            }
        }

        public FormMain()
        {
            InitializeComponent();
            _decodeButtonBaseText = button_Decode.Text;
            _encodeButtonBaseText = button_Encode.Text;
            UpdateConversionButtonText();
            PrepareMainWindowForSplash();
            InitializeNus3BankEncodeMenu();
            InitializeMiniDiscEncodeMenu();
            fileFToolStripMenuItem.DropDownItems.Insert(1, new ToolStripMenuItem("プレイリストから開く (ATRAC1 / DSD / WAV / PCM)", null, (_, _) => OpenExplicitPlaylist()));
            fileFToolStripMenuItem.DropDownItems.Insert(2, new ToolStripMenuItem("プレイリストファイルを読み込んで再生 (.atplaylist)", null, (_, _) => LoadExplicitPlaylist()));
            toolsTToolStripMenuItem.DropDownItems.Add("プレイリスト作成・編集 (.atplaylist)", null, (_, _) => { using var editor = new FormPlaylistEditor(); editor.ShowDialog(this); });
            var portableMenu = new ToolStripMenuItem("AEA / Walkman ATRAC3plus");
            portableMenu.DropDownItems.Add("Playlist / 曲一覧・選曲", null, (_, _) =>
            {
                ShowExplicitPlaylist(new WindowPortablePlaylist());
            });
            portableMenu.DropDownItems.Add("PCM / FLAC / DSD → ATRAC (single final encode)", null, (_, _) =>
            {
                using var converter = new FormPortableEncode();
                converter.ShowDialog(this);
            });
            toolsTToolStripMenuItem.DropDownItems.Add(portableMenu);
            toolsTToolStripMenuItem.DropDownItems.Add("FFmpeg download (gyan.dev) / FFmpegを取得", null, (_, _) =>
            {
                using var downloader = new FormFfmpegDownload();
                downloader.ShowDialog(this);
            });
            DebugInfo("[FormMain] Initialized.");
        }

        private void UpdateConversionButtonText()
        {
            string decodeText = _decodeButtonBaseText;
            string encodeText = _encodeButtonBaseText;
            bool hasInput = Generic.OpenFilePaths is { Length: > 0 };

            if (hasInput)
            {
                string sourceFormat = GetLoadedInputFormatCaption();
                if (button_Decode.Enabled)
                    decodeText = $"{_decodeButtonBaseText} ({sourceFormat}⇒WAV)";

                bool atracEncodeSource = Utils.GetBool("ATRACEncodeSource", false);
                bool showEncodeRoute = !Generic.IsMiniDiscAtrac1Input &&
                    (button_Encode.Enabled || (atracEncodeSource && (Generic.IsATRAC || Generic.IsNus3Bank)));
                if (showEncodeRoute)
                {
                    string targetFormat = GetSelectedEncodeFormatCaption(atracEncodeSource);
                    encodeText = $"{_encodeButtonBaseText} ({sourceFormat}⇒{targetFormat})";
                }
            }

            bool changed = !string.Equals(button_Decode.Text, decodeText, StringComparison.Ordinal) ||
                !string.Equals(button_Encode.Text, encodeText, StringComparison.Ordinal);
            button_Decode.Text = decodeText;
            button_Encode.Text = encodeText;

            if (changed && hasInput)
                DebugInfo($"[FormMain] Conversion button text updated. decode={decodeText}, encode={encodeText}");
        }

        private static string GetLoadedInputFormatCaption()
        {
            if (Generic.IsNus3Bank)
                return NusSoundEncodingMethodCaption;
            if (Generic.IsATRAC)
                return "ATRAC";
            if (Generic.IsWave)
                return "WAV";

            string[] paths = Generic.OriginOpenFilePaths is { Length: > 0 }
                ? Generic.OriginOpenFilePaths
                : Generic.OpenFilePaths;
            string? commonCaption = null;
            foreach (string path in paths)
            {
                string caption = GetFormatCaptionFromExtension(path);
                if (commonCaption is null)
                {
                    commonCaption = caption;
                }
                else if (!string.Equals(commonCaption, caption, StringComparison.OrdinalIgnoreCase))
                {
                    return "Audio";
                }
            }

            return commonCaption ?? "Audio";
        }

        private static string GetFormatCaptionFromExtension(string path)
        {
            return Path.GetExtension(path).ToUpperInvariant() switch
            {
                ".WAV" or ".WAVE" => "WAV",
                ".AT3" or ".AT9" or ".AEA" or ".OMA" or ".OMG" or ".KDR" => "ATRAC",
                ".NUS3BANK" or ".NUB2" => NusSoundEncodingMethodCaption,
                string extension when extension.Length > 1 => extension[1..],
                _ => "Audio"
            };
        }

        private static string GetSelectedEncodeFormatCaption(bool atracEncodeSource)
        {
            if (Generic.IsNus3Bank && atracEncodeSource)
                return NusSoundEncodingMethodCaption;
            if (Generic.Nus3BankEncodeOutput)
                return NusSoundEncodingMethodCaption;
            if (Generic.IsMiniDisc)
                return "MiniDisc";
            if (Generic.ATRACFlag == 2 || Generic.IsWalkman)
                return "Walkman";

            return "ATRAC";
        }

        private void PrepareMainWindowForSplash()
        {
            try
            {
                if (LicenseManager.UsageMode == LicenseUsageMode.Designtime || Utils.GetBool("HideSplash", false))
                {
                    return;
                }

                _opacityBeforeSplash = Opacity;
                _showInTaskbarBeforeSplash = ShowInTaskbar;
                _mainWindowHiddenForSplash = true;
                Opacity = 0d;
                ShowInTaskbar = false;
                DebugInfo("[FormMain] Main window hidden while splash screen is active.");
            }
            catch (Exception ex)
            {
                DebugWarn($"[FormMain] Failed to hide main window before splash. error={ex.Message}");
            }
        }

        private void RestoreMainWindowAfterSplash()
        {
            if (!_mainWindowHiddenForSplash || IsDisposed || Disposing)
            {
                return;
            }

            ShowInTaskbar = _showInTaskbarBeforeSplash;
            Opacity = _opacityBeforeSplash;
            _mainWindowHiddenForSplash = false;
            DebugInfo("[FormMain] Main window restored after splash screen.");
        }

        // 初期化

        /// <summary>
        /// フォームのロード
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FormMain_Load(object sender, EventArgs e)
            => _startupTask = InitializeMainWindowAsync();

        private async Task InitializeMainWindowAsync()
        {
            try
            {
                DebugInfo("[FormMain] Load started.");
                FileVersionInfo ver = FileVersionInfo.GetVersionInfo(Application.ExecutablePath);
                string root = Directory.GetCurrentDirectory();
                string temp = Path.Combine(root, "_temp");
                string tempAudio = Path.Combine(root, "_tempAudio");
                string updateMarker = Path.Combine(root, "updated.dat");
                bool updated = File.Exists(updateMarker);
                if (updated)
                {
                    TopMost = true;
                    TopMost = false;
                }

                FormMainInstance = this;
                WindowSplash? splash = Utils.GetBool("HideSplash") ? null : StartSplash();
                // StartSplash returns after the first render. Startup work counts toward the minimum.
                Task minimumDisplay = splash == null ? Task.CompletedTask : Task.Delay(MinimumSplashDuration);
                try
                {
                    if (Directory.Exists(temp)) Utils.DeleteDirectoryFiles(temp);
                    else Directory.CreateDirectory(temp);
                    if (Directory.Exists(tempAudio)) Utils.DeleteDirectoryFiles(tempAudio);
                    ResetStatus();

                    ReportSplash(splash, Localization.SplashFormConfigCaption);
                    RestoreEncodingMethod();
                    LoadConversionSettings();
                    PrepareStartupUpdate(splash, updated, updateMarker);

                    if (Utils.GetBool("Debugmode"))
                    {
                        ReportSplash(splash, "Initialize Debug window...");
                        InitDebugWindow();
                    }

                    ReportSplash(splash, "Starting...");
                    toolStripStatusLabel_EncMethod.Alignment = ToolStripItemAlignment.Right;
                    Text = ver.FileVersion == null ? "ATRACTool" : $"ATRACTool ( build: {ver.FileVersion} )";
                    panel_Main.BackgroundImage = Resources.SIE;
                    if (!minimumDisplay.IsCompleted)
                    {
                        // Load can return while the transparent main window is still waiting.
                        bool wasEnabled = Enabled;
                        Enabled = false;
                        try { await minimumDisplay; }
                        finally { if (!IsDisposed && !Disposing) Enabled = wasEnabled; }
                    }
                }
                finally
                {
                    try { if (splash != null) splash.Dispatcher.Invoke(splash.Close); }
                    finally { RestoreMainWindowAfterSplash(); }
                }
                if (_isClosing || IsDisposed || Disposing) return;
                Activate();

                if (!Utils.OpenMGCheck64() && !Utils.OpenMGCheck64_32())
                {
                    MessageBox.Show(this, "There are no libraries installed on this PC to process OpenMG.\r\nTo generate files for Walkman, Sony Media Library Earth must be installed.", Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                if (Generic.GlobalException is not null)
                {
                    DebugError($"[FormMain] Global exception detected. error={Generic.GlobalException}");
                    MessageBox.Show(this, string.Format(Localization.UnExpectedCaption, Generic.GlobalException), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                DebugInfo("[FormMain] Load completed.");
            }
            catch (Exception ex)
            {
                DebugError($"[FormMain] Load failed. error={ex}");
                Utils.CreateExceptionLog(ex, true, this);
                Close();
            }
        }

        private static WindowSplash? StartSplash()
        {
            // Complete on first render, or unblock startup if the splash fails to open.
            var ready = new TaskCompletionSource<WindowSplash?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Thread thread = new(() =>
            {
                try
                {
                    var splash = new WindowSplash();
                    splash.ContentRendered += (_, _) => ready.TrySetResult(splash);
                    WpfWindowRegistry.Register(splash);
                    splash.ShowDialog();
                }
                catch (Exception ex) { DebugError("[Splash] Could not show startup window: " + ex); }
                finally { ready.TrySetResult(null); }
            }) { Name = "Splash", IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return ready.Task.GetAwaiter().GetResult();
        }

        private static void ReportSplash(WindowSplash? splash, string message)
        {
            if (splash == null) return;
            splash.Dispatcher.Invoke(() => splash.ProgressMsg = message);
            DebugInfo("[Splash] " + message);
        }

        private void RestoreEncodingMethod()
        {
            int method = Utils.GetInt("ToolStrip", 65535);
            if (method == 4)
            {
                RestoreConfiguredMiniDiscSelection();
                return;
            }
            if (method is < 0 or > 3) return;

            Generic.ATRACFlag = method == 3 ? (sbyte)1 : (sbyte)method;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = method == 0;
            aTRAC9ToolStripMenuItem.Checked = method == 1;
            walkmanToolStripMenuItem.Checked = method == 2;
            if (method == 3) SetNus3BankEncodeOutput(true);
            toolStripDropDownButton_EF.Text = method switch
            {
                0 => "ATRAC3 / ATRAC3+",
                1 => "ATRAC9",
                2 => "Walkman",
                _ => NusSoundEncodingMethodCaption
            };
            EncodeMethodIsATRAC(method != 2);
        }

        private void StartDownloadedUpdate()
        {
            string root = Directory.GetCurrentDirectory();
            string parent = Directory.GetParent(root)?.FullName ?? throw new IOException("Invalid install directory.");
            string workspace = Directory.CreateDirectory(Path.Combine(parent, ".atractool-update-" + Guid.NewGuid().ToString("N"))).FullName;
            string updater = Path.Combine(workspace, "updater.exe");
            try
            {
                // Program.Main requires the original updater even if installation fails.
                File.Copy(Path.Combine(root, "res", "updater.exe"), updater);
                string type = Generic.ApplicationPortable ? "portable" : "release";
                File.WriteAllText(Path.Combine(workspace, "updater.dat"), $"{root}\r\n{type}\r\n{Environment.ProcessId}");
                File.Move(Path.Combine(root, "res", "atractool-rel.zip"), Path.Combine(workspace, "atractool-rel.zip"));
                using var process = Process.Start(new ProcessStartInfo(updater)
                {
                    UseShellExecute = false,
                    WorkingDirectory = workspace
                }) ?? throw new IOException("Updater did not start.");
            }
            catch
            {
                CleanupUpdateWorkspace(workspace);
                throw;
            }
            Close();
        }

        private static void CleanupUpdateWorkspace(string workspace)
        {
            try
            {
                if (!Directory.Exists(workspace) || File.GetAttributes(workspace).HasFlag(FileAttributes.ReparsePoint)) return;
                foreach (string name in new[] { "updater.dat", "atractool-rel.zip", "updater.exe" })
                    File.Delete(Path.Combine(workspace, name));
                Directory.Delete(workspace, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DebugWarn($"[Update] Workspace retained: {workspace}. {ex.Message}");
            }
        }

        private static async Task CleanupAfterUpdaterExitAsync(string workspace, int pid)
        {
            try
            {
                using var updater = Process.GetProcessById(pid);
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                await updater.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (ArgumentException) { } // Updater already exited.
            catch (Exception ex)
            {
                DebugWarn($"[Update] Cleanup deferred: {ex.Message}");
                return;
            }
            CleanupUpdateWorkspace(workspace);
        }

        private void PrepareStartupUpdate(WindowSplash? splash, bool updated, string marker)
        {
            if (!updated)
            {
                if (Utils.GetBool("Check_Update", true)) Shown += StartUpdateCheckAfterShown;
                return;
            }

            try
            {
                ReportSplash(splash, Localization.SplashFormUpdatingCaption);
                string root = Directory.GetParent(Directory.GetCurrentDirectory())!.FullName;
                string[] update = File.ReadLines(marker).Take(3).ToArray();
                File.Delete(marker);
                const string prefix = ".atractool-update-";
                if (update is ["updated.", var name, var processId] && int.TryParse(processId, out int pid) && pid > 0 &&
                    name.StartsWith(prefix, StringComparison.Ordinal) && name.Length == prefix.Length + 32 &&
                    Guid.TryParseExact(name[prefix.Length..], "N", out _))
                    _ = CleanupAfterUpdaterExitAsync(Path.Combine(root, name), pid);
                ReportSplash(splash, Localization.SplashFormUpdatedCaption);
                ShowStartupMessage(Localization.UpdateCompletedCaption, Localization.MSGBoxSuccessCaption, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                DebugWarn($"[FormMain] Startup update check failed. error={ex.Message}");
                ShowStartupMessage("An error occured.\n" + ex, Localization.MSGBoxWarningCaption, MessageBoxIcon.Warning);
            }

            void ShowStartupMessage(string message, string caption, MessageBoxIcon icon)
            {
                if (splash == null) MessageBox.Show(this, message, caption, MessageBoxButtons.OK, icon);
                else MessageBox.Show(message, caption, MessageBoxButtons.OK, icon, MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly);
            }
        }

        #region WindowDebugCommon
        public enum DebugLogLevel
        {
            Info,
            Warn,
            Error
        }

        public readonly struct DebugLogEntry
        {
            public DebugLogEntry(DebugLogLevel level, string message, DateTime timestamp)
            {
                Level = level;
                Message = message ?? "";
                Timestamp = timestamp;
            }

            public DebugLogLevel Level { get; }
            public string Message { get; }
            public DateTime Timestamp { get; }
        }

        private void InitDebugWindow()
        {
            ThreadStart tds = new(RunDebugWindow);
            Thread thread = new(tds)
            {
                Name = "DebugWindow",
                IsBackground = true
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            DWMSG d = new(DebugMessage);
            DebugMessage(thread.Name + " (TID: " + thread.ManagedThreadId.ToString() + " ) started.");
        }
        public static void RunDebugWindow()
        {
            windowDebug = new WindowDebug();
            WindowDebug.WindowDebugInstance = windowDebug;

            windowDebug.Closed += (_, __) =>
            {
                _debugReady.Reset(); // 次回起動に備える
                Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            };

            windowDebug.Show();

            // ★ここで「生成完了」とみなす
            _debugReady.Set();

            // ★起動前に溜まったメッセージを吐く
            FlushQueuedDebugMessages();

            Dispatcher.Run();
        }

        private void CloseDebug()
        {
            CDW cdw = new(CloseDebugWindow);
            windowDebug?.Dispatcher.Invoke(cdw);
        }

        public delegate void CDW();
        public static void CloseDebugWindow()
        {
            windowDebug?.Close();
        }

        public delegate void DWMSG(string message);
        // 互換（既存コードを壊さない）
        private static void DebugMessage(string message) => DebugInfo(message);
        public static void DebugMessageAppend(string message) => DebugInfo(message);

        private static void EnqueueLog(DebugLogLevel level, string message)
        {
            ConversionLog.Write(level.ToString(), message);
            _debugMsgQueue.Enqueue(new DebugLogEntry(level, message, DateTime.Now));
            while (_debugMsgQueue.Count > MaxQueuedDebugMessages && _debugMsgQueue.TryDequeue(out _)) { }

            if (!_debugReady.IsSet) return; // 生成前は溜める
            FlushQueuedDebugMessages();
        }

        private static void FlushQueuedDebugMessages()
        {
            var wd = windowDebug;
            if (wd != null && _debugReady.IsSet)
                wd.ScheduleLogFlush(_debugMsgQueue);
        }

        public sealed class DebugFormInfo
        {
            public string Name { get; init; } = "";
            public string Hwnd { get; init; } = "null";
            public int Pid { get; init; }
            public int Tid { get; init; }
            public bool Visible { get; init; }
            public bool Enabled { get; init; }
            public string WindowState { get; init; } = "";
            public bool HandleCreated { get; init; }
        }

        public sealed class DebugHandleSnapshot
        {
            public int ProcessId { get; init; } // 全体プロセスID
            public double CpuPercent { get; init; }   // ★追加
            public List<DebugFormInfo> Forms { get; init; } = new();
            public string Main { get; init; } = "null";
            public string LPC { get; init; } = "null";
            public string Progress { get; init; } = "null";
            public string Settings { get; init; } = "null";
            public string Preferences { get; init; } = "null";
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        // ★ 追加：OpenForms から型で探して Handle を返す
        private static string GetHandleTextFromOpenForms(Type formType)
        {
            foreach (Form f in Application.OpenForms)
            {
                if (f == null || f.IsDisposed) continue;
                if (f.GetType() != formType) continue;

                // Handle が未作成なら「未作成」と分かる値にしておく（null と区別）
                return f.IsHandleCreated ? "HWND: " + f.Handle.ToString() : "not created";
            }
            return "null";
        }

        public static DebugHandleSnapshot GetDebugHandleSnapshot()
        {
            var fm = FormMainInstance;
            if (fm is null || fm.IsDisposed)
                return new DebugHandleSnapshot();

            if (fm.InvokeRequired)
            {
                var flpc = FormLPC.FormLPCInstance;
                if (flpc is null || flpc.IsDisposed)
                    return (DebugHandleSnapshot)fm.Invoke(new Func<DebugHandleSnapshot>(GetDebugHandleSnapshot));

                if (!fm.IsDisposed && fm is not null)
                {
                    return (DebugHandleSnapshot)fm.Invoke(new Func<DebugHandleSnapshot>(GetDebugHandleSnapshot));
                    //return new DebugHandleSnapshot(); // or return _lastSnapshotCache;
                }
            }

            // ===== WinForms UI スレッド =====
            var snap = new DebugHandleSnapshot
            {
                ProcessId = Environment.ProcessId,
                CpuPercent = GetProcessCpuPercent()
            };

            foreach (Form f in Application.OpenForms)
            {
                if (f == null || f.IsDisposed) continue;
                snap.Forms.Add(MakeFormInfo(f));
            }

            return snap;
        }

        public static DebugFormInfo MakeFormInfo(Form f)
        {
            string hwndText;
            int pid = 0;
            int tid = 0;

            if (f.IsHandleCreated)
            {
                hwndText = "HWND: " + f.Handle.ToString();

                uint upid;
                uint utid = GetWindowThreadProcessId(f.Handle, out upid);
                pid = unchecked((int)upid);
                tid = unchecked((int)utid);
            }
            else
            {
                hwndText = "not created";
            }

            return new DebugFormInfo
            {
                Name = f.GetType().Name,
                Hwnd = hwndText,
                Pid = pid,
                Tid = tid,
                Visible = f.Visible,
                Enabled = f.Enabled,
                WindowState = f.WindowState.ToString(),
                HandleCreated = f.IsHandleCreated
            };
        }

        public static DebugFormInfo MakeWpfWindowInfo(System.Windows.Window w)
        {
            string hwndText;
            int pid = 0;
            int tid = 0;

            IntPtr hwnd = new WindowInteropHelper(w).Handle;

            if (hwnd != IntPtr.Zero)
            {
                hwndText = "HWND: " + hwnd.ToString();

                uint upid;
                uint utid = GetWindowThreadProcessId(hwnd, out upid);
                pid = unchecked((int)upid);
                tid = unchecked((int)utid);
            }
            else
            {
                hwndText = "not created";
            }

            return new DebugFormInfo
            {
                Name = "[WPF] " + w.GetType().Name,
                Hwnd = hwndText,
                Pid = pid,
                Tid = tid,
                Visible = w.IsVisible,
                Enabled = w.IsEnabled,
                WindowState = w.WindowState.ToString(),
                HandleCreated = hwnd != IntPtr.Zero
            };
        }

        private static double GetProcessCpuPercent()
        {
            var p = Process.GetCurrentProcess();

            // 初回
            if (_lastCpuTick == 0)
            {
                _lastCpuTick = Environment.TickCount64;
                _lastCpuTime = p.TotalProcessorTime;
                return 0;
            }

            long nowTick = Environment.TickCount64;
            TimeSpan nowCpu = p.TotalProcessorTime;

            double elapsedMs = nowTick - _lastCpuTick;
            double cpuMs = (nowCpu - _lastCpuTime).TotalMilliseconds;

            _lastCpuTick = nowTick;
            _lastCpuTime = nowCpu;

            if (elapsedMs <= 0) return 0;

            // 100% = 1コア相当。全コア換算に合わせる
            double cpu = (cpuMs / elapsedMs) * 100.0 / Environment.ProcessorCount;
            if (cpu < 0) cpu = 0;
            if (cpu > 100) cpu = 100;
            return cpu;
        }
        #endregion

        public void ResetToInitialState()
        {
            // LPC 関連 UI の無効化・状態リセット
            ActivateOrDeactivateLPC(false);

            // ATRAC 再生 / エンコードソースを使っている場合は _temp を掃除
            if (Utils.GetBool("PlaybackATRAC", false) || Utils.GetBool("ATRACEncodeSource", false))
            {
                Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp\");
            }

            // ラベルや状態を「ファイル未読み込み」の状態へ戻す
            ResetStatus();
        }

        private static void ClearTemporaryJacketFiles()
        {
            string jacketDirectory = Path.Combine(Directory.GetCurrentDirectory(), "_temp", "jacket");
            if (!Directory.Exists(jacketDirectory))
                return;

            try
            {
                DebugInfo($"[FormMain] Temporary jacket cleanup started. path={jacketDirectory}");
                Utils.TryDeleteDirectoryContents(jacketDirectory);

                if (Directory.EnumerateFileSystemEntries(jacketDirectory).Any())
                {
                    DebugWarn($"[FormMain] Temporary jacket cleanup left locked entries. path={jacketDirectory}");
                }
                else
                {
                    DebugInfo($"[FormMain] Temporary jacket cleanup completed. path={jacketDirectory}");
                }
            }
            catch (IOException ex)
            {
                DebugWarn($"[FormMain] Temporary jacket cleanup failed. path={jacketDirectory}, error={ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                DebugWarn($"[FormMain] Temporary jacket cleanup failed. path={jacketDirectory}, error={ex.Message}");
            }
        }

        /// <summary>
        /// ファイルを閉じる
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CloseFileCToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ResetToInitialState();
        }

        /// <summary>
        /// 終了
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ExitXToolStripMenuItem_Click(object sender, EventArgs e)
        {
            /*bool Debugmode = Utils.GetBool("Debugmode", false);
            if (Debugmode)
            {
                CloseDebug();
            }*/
            Close();
        }

        /// <summary>
        /// 変換設定ダイアログ
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ConvertSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using Form FSS = new FormSettings(false);
            FSS.ShowDialog();

            RefreshConversionSettings();
        }

        private static void LoadConversionSettings()
        {
            Generic.EncodeParamAT3 = Utils.GetString("ATRAC3_Params");
            Generic.EncodeParamAT9 = Utils.GetString("ATRAC9_Params");
            Generic.EncodeParamWalkman = Utils.GetString("Walkman_Params");
            Generic.WalkmanEveryFilter = Utils.GetWalkmanSaveFilter(Utils.GetInt("Walkman_EveryFmt_OutputFmt", 1));
            Generic.lpcreate = Utils.GetBool("LPC_Create");
            Generic.IsAT3PS3 = Utils.GetInt("ATRAC3_Console") == 1;
            Generic.IsAT9PS4 = Utils.GetInt("ATRAC9_Console") == 1;
            Generic.IsAT3LoopPoint = Utils.GetBool("ATRAC3_LoopPoint");
            Generic.IsAT3LoopSound = Utils.GetBool("ATRAC3_LoopSound");
            Generic.IsAT9LoopPoint = Utils.GetBool("ATRAC9_LoopPoint");
            Generic.IsAT9LoopSound = Utils.GetBool("ATRAC9_LoopSound");
        }

        internal static void RefreshConversionSettings()
        {
            LoadConversionSettings();
            var preview = FormLPC.FormLPCInstance;
            if (preview == null || preview.IsDisposed || preview.Disposing) return;
            ApplyPreviewCaution(preview, refreshing: true);
        }

        private static void ApplyPreviewCaution(FormLPC preview, bool refreshing)
        {
            bool at3 = Generic.IsAT3LoopPoint || Generic.IsAT3LoopSound;
            bool at9 = Generic.IsAT9LoopPoint || Generic.IsAT9LoopSound;
            if (at3 || (at9 && (!refreshing || !Generic.lpcreate)))
            {
                string codec = at3 && at9 ? "ATRAC3/ATRAC9" : at3 ? "ATRAC3" : "ATRAC9";
                if (refreshing) preview.SetLoopPreviewChecked(false);
                preview.CautionLabel = $"[{codec}] {EncodePreviewCautionCaption}";
            }
            else
            {
                preview.CautionLabel = Generic.lpcreate
                    ? "LPC Enabled. The settings made on this screen are for confirmation only and will not be reflected in the actual output."
                    : string.Empty;
            }
        }

        /// <summary>
        /// バージョン情報ダイアログの表示
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void AboutATRACToolToolStripMenuItem_Click(object sender, EventArgs e)
        {
            /*FormAbout formAbout = new();
            formAbout.ShowDialog();
            formAbout.Dispose();*/
            WindowAbout window = new();
            WpfWindowRegistry.Register(window);
            window.ShowDialog();
        }

        private static string ExtractVersionInfo(string raw)
        {
            string versionInfo = (raw ?? string.Empty).Trim();
            return versionInfo.Length <= 8 ? string.Empty : versionInfo[8..].Trim();
        }

        private static int CompareVersions(string? currentVersion, string? latestVersion)
        {
            int comparison = Version.TryParse(currentVersion, out Version? current) && Version.TryParse(latestVersion, out Version? latest)
                ? current.CompareTo(latest)
                : string.Compare(currentVersion, latestVersion, StringComparison.OrdinalIgnoreCase);

            return comparison < 0 ? -1 : comparison > 0 ? 1 : 0;
        }

        /// <summary>
        /// アップデート確認
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void CheckForUpdatesUToolStripMenuItem_Click(object sender, EventArgs e)
        {
            bool IsDebug = Utils.GetBool("Debugmode");
            DebugInfo($"[UpdateCheck] Manual check started. debug={IsDebug}");

            if (NetworkInterface.GetIsNetworkAvailable())
            {
                if (IsDebug)
                {
                    MessageBox.Show(Localization.DebugmodeEnableWarningCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    try
                    {
                        string hv = null!;

                        using Stream hcs = await Task.Run(() => Common.Network.GetWebStreamAsync(appUpdatechecker, Common.Network.GetUri("https://raw.githubusercontent.com/XyLe-GBP/ATRACTool-Reloaded/master/VERSIONINFO")));
                        using StreamReader hsr = new(hcs);
                        hv = await Task.Run(() => hsr.ReadToEndAsync());
                        Common.Generic.GitHubLatestVersion = ExtractVersionInfo(hv);
                        DebugInfo($"[UpdateCheck] Latest version fetched. latest={Common.Generic.GitHubLatestVersion}");

                        string dummyver = "1.23.4567.890";

                        switch (CompareVersions(dummyver, Common.Generic.GitHubLatestVersion))
                        {
                            case -1:
                                {
                                    DialogResult dr = MessageBox.Show(Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + dummyver + "\n" + Localization.UpdateConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                    if (dr == DialogResult.Yes)
                                    {
                                        WindowUpdateApplicationType fuat = new();
                                        WpfWindowRegistry.Register(fuat);
                                        bool? fuatdr = fuat.ShowDialog();

                                        switch (fuatdr)
                                        {
                                            case true:
                                                break;
                                            case false:
                                                MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                                return;
                                        }

                                        if (File.Exists(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip"))
                                        {
                                            File.Delete(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip");
                                        }

                                        Common.Generic.ProcessFlag = Constants.ProcessType.Update;
                                        Common.Generic.ProgressMax = 100;
                                        using FormProgress form = new();
                                        form.ShowDialog(this);

                                        if (Common.Generic.Result == false)
                                        {
                                            Common.Generic.cts.Dispose();
                                            MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxAbortedCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                            return;
                                        }

                                        DialogResult dr2 = MessageBox.Show(Localization.DebugModeUpdateConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                                        if (dr2 == DialogResult.Yes)
                                        {
                                            StartDownloadedUpdate();
                                            return;
                                        }
                                        else
                                        {
                                            if (File.Exists(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip"))
                                            {
                                                File.Delete(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip");
                                            }
                                            return;
                                        }
                                    }
                                    else
                                    {
                                        DialogResult dr2 = MessageBox.Show(Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + dummyver + "\n" + Localization.SiteOpenCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                        if (dr2 == DialogResult.Yes)
                                        {
                                            Common.Utils.OpenURI("https://github.com/XyLe-GBP/ATRACTool-Reloaded/releases");
                                            return;
                                        }
                                        else
                                        {
                                            return;
                                        }
                                    }
                                }
                            case 0:
                                break;
                            case 1:
                                throw new Exception(Common.Generic.GitHubLatestVersion + " < " + dummyver + "\nあんたバカぁ？");
                        }
                        return;
                    }
                    catch (Exception ex)
                    {
                        DebugWarn($"[UpdateCheck] Check failed. error={ex.Message}");
                        return;
                    }
                }
                else // No Debugmode
                {
                    try
                    {
                        string hv = null!;

                        using Stream hcs = await Task.Run(() => Common.Network.GetWebStreamAsync(appUpdatechecker, Common.Network.GetUri("https://raw.githubusercontent.com/XyLe-GBP/ATRACTool-Reloaded/master/VERSIONINFO")));
                        using StreamReader hsr = new(hcs);
                        hv = await Task.Run(hsr.ReadToEndAsync);
                        Common.Generic.GitHubLatestVersion = ExtractVersionInfo(hv);
                        DebugInfo($"[UpdateCheck] Latest version fetched. latest={Common.Generic.GitHubLatestVersion}");

                        FileVersionInfo ver = FileVersionInfo.GetVersionInfo(Application.ExecutablePath);

                        if (ver.FileVersion != null)
                        {
                            switch (CompareVersions(ver.FileVersion, Common.Generic.GitHubLatestVersion))
                            {
                                case -1:
                                    DialogResult dr = MessageBox.Show(Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + ver.FileVersion + "\n" + Localization.UpdateConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                    if (dr == DialogResult.Yes)
                                    {
                                        WindowUpdateApplicationType fuat = new();
                                        bool? fuatdr = fuat.ShowDialog();

                                        switch (fuatdr)
                                        {
                                            case true:
                                                break;
                                            case false:
                                                MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                                return;
                                        }

                                        if (File.Exists(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip"))
                                        {
                                            File.Delete(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip");
                                        }

                                        Common.Generic.ProcessFlag = Constants.ProcessType.Update;
                                        Common.Generic.ProgressMax = 100;
                                        using FormProgress form = new();
                                        form.ShowDialog(this);

                                        if (Common.Generic.Result == false)
                                        {
                                            Common.Generic.cts.Dispose();
                                            MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxAbortedCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                            return;
                                        }

                                        StartDownloadedUpdate();
                                        return;
                                    }
                                    else
                                    {
                                        DialogResult dr2 = MessageBox.Show(this, Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + ver.FileVersion + "\n" + Localization.SiteOpenCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                        if (dr2 == DialogResult.Yes)
                                        {
                                            Common.Utils.OpenURI("https://github.com/XyLe-GBP/ATRACTool-Reloaded/releases");
                                            return;
                                        }
                                        else
                                        {
                                            return;
                                        }
                                    }
                                case 0:
                                    MessageBox.Show(this, Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + ver.FileVersion + "\n" + Localization.UptodateCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    break;
                                case 1:
                                    throw new Exception(Common.Generic.GitHubLatestVersion + " < " + ver.FileVersion.ToString() + "\nあんたバカぁ？");
                            }
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        DebugError($"[UpdateCheck] Manual check failed. error={ex}");
                        MessageBox.Show(this, string.Format(Localization.UnExpectedCaption, ex.ToString()), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                }
            }
            else
            {
                DebugWarn("[UpdateCheck] Manual check skipped: network unavailable.");
                MessageBox.Show(this, Localization.NetworkNotConnectedCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        /// <summary>
        /// (Task) アプリケーション起動時のアップデート確認
        /// </summary>
        /// <returns></returns>
        private async void StartUpdateCheckAfterShown(object? sender, EventArgs e)
        {
            Shown -= StartUpdateCheckAfterShown;
            checkForUpdatesUToolStripMenuItem.Enabled = false;
            try
            {
                await CheckForUpdatesForInit();
            }
            catch (Exception ex) { DebugWarn("[UpdateCheck] Startup check failed. " + ex.Message); }
            finally
            {
                if (!_isClosing && !IsDisposed) checkForUpdatesUToolStripMenuItem.Enabled = true;
            }
        }

        private async Task<string?> ReadStartupUpdateVersionAsync()
        {
            using Stream stream = await Common.Network.GetWebStreamAsync(appUpdatechecker,
                Common.Network.GetUri("https://raw.githubusercontent.com/XyLe-GBP/ATRACTool-Reloaded/master/VERSIONINFO"));
            using var reader = new StreamReader(stream);
            string version = ExtractVersionInfo(await reader.ReadToEndAsync());
            return _isClosing || IsDisposed || Disposing ? null : version;
        }

        // An update prompt must not interrupt a modal conversion or settings dialog.
        private async Task<bool> CanShowStartupUpdateAsync()
        {
            if (_isClosing || IsDisposed || Disposing) return false;
            if (ActiveForm == this) return true;
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void ActivatedMain(object? sender, EventArgs e) => ready.TrySetResult(true);
            void ClosedMain(object? sender, FormClosedEventArgs e) => ready.TrySetResult(false);
            Activated += ActivatedMain;
            FormClosed += ClosedMain;
            try { return await ready.Task && !_isClosing && !IsDisposed; }
            finally { Activated -= ActivatedMain; FormClosed -= ClosedMain; }
        }

        private async Task CheckForUpdatesForInit()
        {
            bool IsDebug = Utils.GetBool("Debugmode");
            DebugInfo($"[UpdateCheck] Startup check started. debug={IsDebug}");

            if (NetworkInterface.GetIsNetworkAvailable())
            {
                if (IsDebug)
                {
                    MessageBox.Show(Localization.DebugmodeEnableWarningCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    try
                    {
                        string? version = await ReadStartupUpdateVersionAsync();
                        if (version == null) return;
                        Common.Generic.GitHubLatestVersion = version;
                        DebugInfo($"[UpdateCheck] Latest version fetched. latest={Common.Generic.GitHubLatestVersion}");

                        string dummyver = "1.23.4567.890";

                        switch (CompareVersions(dummyver, Common.Generic.GitHubLatestVersion))
                        {
                            case -1:
                                {
                                    if (!await CanShowStartupUpdateAsync()) return;
                                    DialogResult dr = MessageBox.Show(this, Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + dummyver + "\n" + Localization.UpdateConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                    if (dr == DialogResult.Yes)
                                    {
                                        using FormUpdateApplicationType fuat = new();
                                        DialogResult fuatdr = fuat.ShowDialog();

                                        switch (fuatdr)
                                        {
                                            case DialogResult.OK:
                                                break;
                                            case DialogResult.Cancel:
                                                MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                                return;
                                        }

                                        if (File.Exists(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip"))
                                        {
                                            File.Delete(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip");
                                        }

                                        Common.Generic.ProcessFlag = Constants.ProcessType.Update;
                                        Common.Generic.ProgressMax = 100;
                                        using FormProgress form = new();
                                        form.ShowDialog(this);

                                        if (Common.Generic.Result == false)
                                        {
                                            Common.Generic.cts.Dispose();
                                            MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxAbortedCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                            return;
                                        }

                                        DialogResult dr2 = MessageBox.Show(Localization.DebugModeUpdateConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                                        if (dr2 == DialogResult.Yes)
                                        {
                                            StartDownloadedUpdate();
                                            return;
                                        }
                                        else
                                        {
                                            if (File.Exists(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip"))
                                            {
                                                File.Delete(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip");
                                            }
                                            return;
                                        }
                                    }
                                    else
                                    {
                                        DialogResult dr2 = MessageBox.Show(Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + dummyver + "\n" + Localization.SiteOpenCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                        if (dr2 == DialogResult.Yes)
                                        {
                                            Common.Utils.OpenURI("https://github.com/XyLe-GBP/ATRACTool-Reloaded/releases");
                                            return;
                                        }
                                        else
                                        {
                                            return;
                                        }
                                    }
                                }
                            case 0:
                                break;
                            case 1:
                                throw new Exception(Common.Generic.GitHubLatestVersion + " < " + dummyver + "\nあんたバカぁ？");
                        }
                        return;
                    }
                    catch (Exception ex)
                    {
                        DebugWarn($"[UpdateCheck] Check failed. error={ex.Message}");
                        return;
                    }
                }
                else // No Debugmode
                {
                    try
                    {
                        string? version = await ReadStartupUpdateVersionAsync();
                        if (version == null) return;
                        Common.Generic.GitHubLatestVersion = version;
                        DebugInfo($"[UpdateCheck] Latest version fetched. latest={Common.Generic.GitHubLatestVersion}");

                        FileVersionInfo ver = FileVersionInfo.GetVersionInfo(Application.ExecutablePath);

                        if (ver.FileVersion != null)
                        {
                            switch (CompareVersions(ver.FileVersion, Common.Generic.GitHubLatestVersion))
                            {
                                case -1:
                                    if (!await CanShowStartupUpdateAsync()) return;
                                    DialogResult dr = MessageBox.Show(this, Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + ver.FileVersion + "\n" + Localization.UpdateConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                    if (dr == DialogResult.Yes)
                                    {
                                        using FormUpdateApplicationType fuat = new();
                                        DialogResult fuatdr = fuat.ShowDialog();

                                        switch (fuatdr)
                                        {
                                            case DialogResult.OK:
                                                break;
                                            case DialogResult.Cancel:
                                                MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                                return;
                                        }

                                        if (File.Exists(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip"))
                                        {
                                            File.Delete(Directory.GetCurrentDirectory() + @"\res\atractool-rel.zip");
                                        }

                                        Common.Generic.ProcessFlag = Constants.ProcessType.Update;
                                        Common.Generic.ProgressMax = 100;
                                        using FormProgress form = new();
                                        form.ShowDialog(this);

                                        if (Common.Generic.Result == false)
                                        {
                                            Common.Generic.cts.Dispose();
                                            MessageBox.Show(Localization.CancelledCaption, Localization.MSGBoxAbortedCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                            return;
                                        }
                                        StartDownloadedUpdate();
                                        return;
                                    }
                                    else
                                    {
                                        DialogResult dr2 = MessageBox.Show(Localization.LatestCaption + Common.Generic.GitHubLatestVersion + "\n" + Localization.CurrentCaption + ver.FileVersion + "\n" + Localization.SiteOpenCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                                        if (dr2 == DialogResult.Yes)
                                        {
                                            Common.Utils.OpenURI("https://github.com/XyLe-GBP/ATRACTool-Reloaded/releases");
                                            return;
                                        }
                                        else
                                        {
                                            return;
                                        }
                                    }
                                case 0:
                                    break;
                                case 1:
                                    throw new Exception(Common.Generic.GitHubLatestVersion + " < " + ver.FileVersion.ToString() + "\nあんたバカぁ？");
                            }
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        DebugWarn($"[UpdateCheck] Check failed. error={ex.Message}");
                        return;
                    }
                }
            }
            else
            {
                return;
            }
        }

        // ステータスバー

        private void InitializeNus3BankEncodeMenu()
        {
            if (nus3bankToolStripMenuItem is not null)
                return;

            nus3bankToolStripMenuItem = new ToolStripMenuItem(NusSoundEncodingMethodCaption)
            {
                Name = "nus3bankToolStripMenuItem",
                BackColor = Color.White,
                ForeColor = Color.FromArgb(31, 35, 40)
            };
            nus3bankToolStripMenuItem.Click += NUS3BANKToolStripMenuItem_Click;

            int insertIndex = toolStripDropDownButton_EF.DropDownItems.IndexOf(toolStripMenuItem3);
            if (insertIndex < 0)
                insertIndex = Math.Min(2, toolStripDropDownButton_EF.DropDownItems.Count);

            toolStripDropDownButton_EF.DropDownItems.Insert(insertIndex, nus3bankToolStripMenuItem);
            nus3bankToolStripMenuItem.Visible = false;
            nus3bankToolStripMenuItem.Enabled = false;
            aTRAC3ATRAC3ToolStripMenuItem.CheckedChanged += ExistingEncodeToolStripMenuItem_CheckedChanged;
            aTRAC9ToolStripMenuItem.CheckedChanged += ExistingEncodeToolStripMenuItem_CheckedChanged;
            walkmanToolStripMenuItem.CheckedChanged += ExistingEncodeToolStripMenuItem_CheckedChanged;
        }

        private void InitializeMiniDiscEncodeMenu()
        {
            if (miniDiscToolStripMenuItem is not null)
                return;

            miniDiscToolStripMenuItem = new ToolStripMenuItem("MiniDisc")
            {
                Name = "miniDiscToolStripMenuItem",
                BackColor = Color.White,
                ForeColor = Color.FromArgb(31, 35, 40)
            };
            miniDiscSpToolStripMenuItem = new ToolStripMenuItem("SP (ATRAC1, 292 kbps)")
            {
                ToolTipText = "Original MiniDisc SP mode (.aea, 44.1 kHz)"
            };
            miniDiscLp2ToolStripMenuItem = new ToolStripMenuItem("LP2 (ATRAC3, 132 kbps)")
            {
                ToolTipText = "MiniDisc MDLP LP2 mode (.at3, 44.1 kHz)"
            };
            miniDiscLp4ToolStripMenuItem = new ToolStripMenuItem("LP4 (ATRAC3, 66 kbps)")
            {
                ToolTipText = "MiniDisc MDLP LP4 mode (.at3, 44.1 kHz)"
            };

            miniDiscSpToolStripMenuItem.Click += (_, _) => SelectMiniDiscEncodeMode(Constants.MiniDiscMode.SP);
            miniDiscLp2ToolStripMenuItem.Click += (_, _) => SelectMiniDiscEncodeMode(Constants.MiniDiscMode.LP2);
            miniDiscLp4ToolStripMenuItem.Click += (_, _) => SelectMiniDiscEncodeMode(Constants.MiniDiscMode.LP4);
            miniDiscToolStripMenuItem.DropDownItems.AddRange(
            [
                miniDiscSpToolStripMenuItem,
                miniDiscLp2ToolStripMenuItem,
                miniDiscLp4ToolStripMenuItem
            ]);

            int separatorIndex = toolStripDropDownButton_EF.DropDownItems.IndexOf(toolStripMenuItem3);
            int insertIndex = separatorIndex >= 0
                ? separatorIndex + 1
                : toolStripDropDownButton_EF.DropDownItems.IndexOf(walkmanToolStripMenuItem);
            if (insertIndex < 0)
                insertIndex = toolStripDropDownButton_EF.DropDownItems.Count;
            toolStripDropDownButton_EF.DropDownItems.Insert(insertIndex, miniDiscToolStripMenuItem);
            UpdateMiniDiscMenuChecks();
        }

        private void SelectMiniDiscEncodeMode(Constants.MiniDiscMode mode)
        {
            if (mode == Constants.MiniDiscMode.SP && !File.Exists(Generic.ATRAC1tool))
            {
                MessageBox.Show(
                    this,
                    "MiniDisc SP requires 'res\\atracdenc.exe'. Rebuild or reinstall the application to restore this file.",
                    Localization.MSGBoxErrorCaption,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            SetMiniDiscEncodeMode(mode, saveConfiguration: true);
        }

        private void RestoreConfiguredMiniDiscSelection()
        {
            int configuredMode = Utils.GetInt("MiniDisc_Mode", (int)Constants.MiniDiscMode.LP2);
            Constants.MiniDiscMode mode = Enum.IsDefined(typeof(Constants.MiniDiscMode), configuredMode)
                ? (Constants.MiniDiscMode)configuredMode
                : Constants.MiniDiscMode.LP2;
            SetMiniDiscEncodeMode(mode, saveConfiguration: false);
        }

        private void SetMiniDiscEncodeMode(Constants.MiniDiscMode mode, bool saveConfiguration)
        {
            SetNus3BankEncodeOutput(false);
            Generic.IsMiniDisc = true;
            Generic.MiniDiscEncodeMode = mode;
            Generic.ATRACFlag = 0;
            Generic.lpcreate = false;

            aTRAC3ATRAC3ToolStripMenuItem.Checked = false;
            aTRAC9ToolStripMenuItem.Checked = false;
            walkmanToolStripMenuItem.Checked = false;
            if (miniDiscToolStripMenuItem is not null)
                miniDiscToolStripMenuItem.Checked = true;
            UpdateMiniDiscMenuChecks();

            toolStripDropDownButton_EF.Text = mode switch
            {
                Constants.MiniDiscMode.SP => "MiniDisc SP (ATRAC1)",
                Constants.MiniDiscMode.LP4 => "MiniDisc LP4 (ATRAC3)",
                _ => "MiniDisc LP2 (ATRAC3)"
            };
            EncodeMethodIsATRAC(true);

            if (saveConfiguration)
            {
                Config.Entry["MiniDisc_Mode"].Value = ((int)mode).ToString();
                Config.Entry["ToolStrip"].Value = "4";
                Config.Save(xmlpath);
            }
        }

        private void ClearMiniDiscEncodeSelection()
        {
            bool wasLoopUnsupported = Generic.IsMiniDisc || Generic.IsWalkman;
            Generic.IsMiniDisc = false;
            if (miniDiscToolStripMenuItem is not null)
                miniDiscToolStripMenuItem.Checked = false;
            UpdateMiniDiscMenuChecks();

            if (wasLoopUnsupported && button_Encode.Enabled)
            {
                groupBox_Loop.Enabled = true;
                if (FormLPC.FormLPCInstance is not null)
                    FormLPC.FormLPCInstance.checkBox_LoopEnable.Enabled = true;
            }
        }

        private void ApplyUnsupportedEncodeLoopRestrictions()
        {
            if (!Generic.IsMiniDisc && !Generic.IsWalkman)
                return;

            Generic.lpcreate = false;
            groupBox_Loop.Enabled = false;
            if (FormLPC.FormLPCInstance is not null)
            {
                FormLPC.FormLPCInstance.ApplyUnsupportedEncodeLoopUi();
                FormLPC.FormLPCInstance.CautionLabel = EncodePreviewCautionCaption;
            }
        }

        private void UpdateMiniDiscMenuChecks()
        {
            if (miniDiscSpToolStripMenuItem is not null)
                miniDiscSpToolStripMenuItem.Checked = Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.SP;
            if (miniDiscLp2ToolStripMenuItem is not null)
                miniDiscLp2ToolStripMenuItem.Checked = Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.LP2;
            if (miniDiscLp4ToolStripMenuItem is not null)
                miniDiscLp4ToolStripMenuItem.Checked = Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.LP4;
        }

        private bool ShouldShowNus3BankEncodeMenu()
        {
            return Generic.OpenFilePaths is not null && Generic.OpenFilePaths.Length > 1;
        }

        private void UpdateNus3BankEncodeMenuAvailability()
        {
            bool show = ShouldShowNus3BankEncodeMenu();
            if (nus3bankToolStripMenuItem is not null)
            {
                nus3bankToolStripMenuItem.Visible = show;
                nus3bankToolStripMenuItem.Enabled = show;
            }

            if (show)
            {
                RestoreConfiguredNus3BankEncodeSelection();
                ApplyUnsupportedEncodeLoopRestrictions();
                return;
            }

            if (Common.Generic.Nus3BankEncodeOutput || Utils.GetInt("ToolStrip", 65535) == 3 || nus3bankToolStripMenuItem?.Checked == true)
            {
                SetNus3BankEncodeOutput(false);
                if (Generic.OpenFilePaths is not null && Generic.OpenFilePaths.Length == 1)
                    SelectAtrac9EncodeMenuWithoutSaving();
            }
            ApplyUnsupportedEncodeLoopRestrictions();
        }

        private void RestoreConfiguredNus3BankEncodeSelection()
        {
            if (!ShouldShowNus3BankEncodeMenu() || Utils.GetInt("ToolStrip", 65535) != 3)
                return;

            Common.Generic.ATRACFlag = Common.Generic.Nus3BankEncodeCodecFlag;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = false;
            aTRAC9ToolStripMenuItem.Checked = false;
            walkmanToolStripMenuItem.Checked = false;
            SetNus3BankEncodeOutput(true);
            toolStripDropDownButton_EF.Text = NusSoundEncodingMethodCaption;
            EncodeMethodIsATRAC(true);
        }

        private void SelectAtrac9EncodeMenuWithoutSaving()
        {
            Common.Generic.ATRACFlag = 1;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = false;
            aTRAC9ToolStripMenuItem.Checked = true;
            walkmanToolStripMenuItem.Checked = false;
            toolStripDropDownButton_EF.Text = "ATRAC9";
            EncodeMethodIsATRAC(true);
        }
        private void ExistingEncodeToolStripMenuItem_CheckedChanged(object? sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem { Checked: true })
            {
                SetNus3BankEncodeOutput(false);
                ClearMiniDiscEncodeSelection();
            }
        }

        private void SetNus3BankEncodeOutput(bool enabled)
        {
            Common.Generic.Nus3BankEncodeOutput = enabled;
            if (!enabled)
            {
                Common.Generic.Nus3BankEncodeStreamSettings.Clear();
                Common.Generic.Nus3BankEncodeSamplingRate = 0;
            }

            if (nus3bankToolStripMenuItem is not null && nus3bankToolStripMenuItem.Checked != enabled)
                nus3bankToolStripMenuItem.Checked = enabled;
        }

        private void NUS3BANKToolStripMenuItem_Click(object? sender, EventArgs e)
        {
            if (!ShouldShowNus3BankEncodeMenu())
            {
                UpdateNus3BankEncodeMenuAvailability();
                return;
            }

            ATRAC9ToolStripMenuItem_Click(sender ?? this, e);
            Config.Entry["ToolStrip"].Value = "3";
            Config.Save(xmlpath);
            aTRAC9ToolStripMenuItem.Checked = false;
            SetNus3BankEncodeOutput(true);
            ClearMiniDiscEncodeSelection();
            Common.Generic.Nus3BankEncodeCodecFlag = 0;
            toolStripDropDownButton_EF.Text = NusSoundEncodingMethodCaption;
            UpdateConversionButtonText();
        }
        private void ATRAC3ATRAC3ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ClearMiniDiscEncodeSelection();
            Config.Entry["ToolStrip"].Value = "0";
            Config.Save(xmlpath);
            Common.Generic.ATRACFlag = 0;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = true;
            aTRAC9ToolStripMenuItem.Checked = false;
            walkmanToolStripMenuItem.Checked = false;
            toolStripDropDownButton_EF.Text = "ATRAC3 / ATRAC3+";
            EncodeMethodIsATRAC(true);
            if (FormLPC.FormLPCInstance is not null)
            {
                FormLPC.FormLPCInstance.checkBox_LoopEnable.Enabled = true;
                if (Generic.IsAT3LoopPoint || Generic.IsAT3LoopSound)
                {
                    if (Generic.IsAT9LoopPoint || Generic.IsAT9LoopSound)
                    {
                        FormLPC.FormLPCInstance.SetLoopPreviewChecked(false);
                        FormLPC.FormLPCInstance.CautionLabel = "[ATRAC3/ATRAC9] Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                    }
                    else
                    {
                        FormLPC.FormLPCInstance.SetLoopPreviewChecked(false);
                        FormLPC.FormLPCInstance.CautionLabel = "[ATRAC3] Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                    }
                }
                else if (Generic.lpcreate)
                {
                    FormLPC.FormLPCInstance.CautionLabel = "LPC Enabled. The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                }
                else
                {
                    if (Generic.IsAT9LoopPoint || Generic.IsAT9LoopSound)
                    {
                        FormLPC.FormLPCInstance.SetLoopPreviewChecked(false);
                        FormLPC.FormLPCInstance.CautionLabel = "[ATRAC9] Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                    }
                    else
                    {
                        FormLPC.FormLPCInstance.CautionLabel = string.Empty;
                    }
                }
            }
        }

        private void ATRAC9ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ClearMiniDiscEncodeSelection();
            Config.Entry["ToolStrip"].Value = "1";
            Config.Save(xmlpath);
            Common.Generic.ATRACFlag = 1;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = false;
            aTRAC9ToolStripMenuItem.Checked = true;
            walkmanToolStripMenuItem.Checked = false;
            toolStripDropDownButton_EF.Text = "ATRAC9";
            EncodeMethodIsATRAC(true);
            if (FormLPC.FormLPCInstance is not null)
            {
                FormLPC.FormLPCInstance.checkBox_LoopEnable.Enabled = true;
                if (Generic.IsAT9LoopPoint || Generic.IsAT9LoopSound)
                {
                    if (Generic.IsAT3LoopPoint || Generic.IsAT3LoopSound)
                    {
                        FormLPC.FormLPCInstance.SetLoopPreviewChecked(false);
                        FormLPC.FormLPCInstance.CautionLabel = "[ATRAC3/ATRAC9] Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                    }
                    else
                    {
                        FormLPC.FormLPCInstance.SetLoopPreviewChecked(false);
                        FormLPC.FormLPCInstance.CautionLabel = "[ATRAC9] Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                    }
                }
                else if (Generic.lpcreate)
                {
                    FormLPC.FormLPCInstance.CautionLabel = "LPC Enabled. The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                }
                else
                {
                    if (Generic.IsAT3LoopPoint || Generic.IsAT3LoopSound)
                    {
                        FormLPC.FormLPCInstance.SetLoopPreviewChecked(false);
                        FormLPC.FormLPCInstance.CautionLabel = "[ATRAC3] Caution: The settings made on this screen are for confirmation only and will not be reflected in the actual output.";
                    }
                    else
                    {
                        FormLPC.FormLPCInstance.CautionLabel = string.Empty;
                    }

                }
            }
        }

        private void walkmanToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ClearMiniDiscEncodeSelection();
            Config.Entry["ToolStrip"].Value = "2";
            Config.Save(xmlpath);
            Common.Generic.ATRACFlag = 2;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = false;
            aTRAC9ToolStripMenuItem.Checked = false;
            walkmanToolStripMenuItem.Checked = true;
            toolStripDropDownButton_EF.Text = "Walkman";
            EncodeMethodIsATRAC(false);
        }

        // ボタン

        /// <summary>
        /// Decode ATRAC File(s).
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Button_Decode_Click(object sender, EventArgs e) => RunFileConversion(DecodeSelection);

        private void RunFileConversion(Action convert)
        {
            try { convert(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                ShowConversionError(ex);
                ResetStatus();
            }
        }

        private void DecodeSelection()
        {
            Config.Load(xmlpath);

            bool manual = Utils.GetBool("Save_IsManual", false);
            bool IsFasterATRAC = Utils.GetBool("FasterATRAC", false);
            bool IsPlayingATRAC = Utils.GetBool("PlaybackATRAC", false);

            if (Generic.IsPlaybackNus3Bank)
            {
                ActivateOrDeactivateLPC(false);
            }

            if (IsPlayingATRAC && Generic.IsATRAC && !Generic.IsNus3Bank && !IsFasterATRAC) // ATRAC再生が有効
            {
                if (manual)
                {
                    MessageBox.Show(this, Localization.ATRACPlaybackEnabledSpecLocationWarning, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                ActivateOrDeactivateLPC(false);

                if (Generic.pATRACOpenFilePaths.Length == 1) // 単一
                {
                    SaveFileDialog sfd = new()
                    {
                        FileName = Common.Utils.SFDRandomNumber(),
                        InitialDirectory = "",
                        Filter = Localization.WAVEFilter,
                        FilterIndex = 1,
                        Title = Localization.SaveDialogTitle,
                        OverwritePrompt = true,
                        RestoreDirectory = true
                    };
                    if (sfd.ShowDialog() == DialogResult.OK)
                    {
                        PublishConvertedFile(Generic.pATRACOpenFilePaths[0], sfd.FileName);
                        if (File.Exists(sfd.FileName))
                        {
                            MessageBox.Show(this, Localization.DecodeSuccessCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                            Utils.ShowFolder(sfd.FileName, Utils.GetBool("ShowFolder", true));
                            ResetStatus();
                            return;
                        }
                        else
                        {
                            Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                            MessageBox.Show(this, string.Format("{0}\n\nLog: {1}", Localization.DecodeErrorCaption, Common.Utils.LogSplit(Common.Generic.Log)), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            ResetStatus();
                            return;
                        }
                    }
                    else // Cancelled
                    {
                        ResetStatus();
                        return;
                    }
                }
                else // 複数
                {
                    FolderBrowserDialog fbd = new()
                    {
                        Description = Localization.FolderSaveDialogTitle,
                        RootFolder = Environment.SpecialFolder.MyDocuments,
                        SelectedPath = @"",
                    };
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        Generic.FolderSavePath = fbd.SelectedPath;
                        MoveDecodedTempOutputsToFolder(Generic.pATRACOpenFilePaths);
                        return;
                    }
                    else // Cancelled
                    {
                        ResetStatus();
                        return;
                    }
                }
            }
            else if (IsFasterATRAC && IsPlayingATRAC && Generic.IsATRAC && !Generic.IsNus3Bank)
            {
                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
            }
            else // ATRAC再生が無効
            {
                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
            }

            toolStripStatusLabel_Status.ForeColor = Color.FromArgb(0, 0, 0, 0);
            Generic.IsPlaybackNus3Bank = false;
            Generic.IsATRACLooped = false;
            Generic.Nus3BankDecodeToFolder = false;
            Generic.Nus3BankExtractEmbedded = false;
            SetNus3BankEncodeOutput(false);
            Generic.Nus3BankEncodeCodecFlag = 0;
            Generic.Nus3BankEncodeStreamSettings.Clear();
            Generic.Nus3BankPlaybackTempPaths.Clear();
            Generic.Nus3BankPlaybackOriginPaths = null!;
            Generic.Nus3BankOutputCount = 0;

            if (HasNus3BankInputs())
            {
                var (nus3ExtractableCount, nus3WavOutputCount) = GetNus3BankToneCounts();
                if (nus3ExtractableCount <= 0 && nus3WavOutputCount <= 0)
                {
                    MessageBox.Show(this, "No decodable RIFF/WAVE PCM, ATRAC3, ATRAC9, or IVAG subfiles were found in the selected NUS3/NUB2 file(s).", Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    ResetStatus();
                    return;
                }

                DialogResult extractDialogResult = MessageBox.Show(this, Localization.Nus3BankRawExtractConfirmCaption, Localization.MSGBoxConfirmCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                Generic.Nus3BankExtractEmbedded = extractDialogResult == DialogResult.Yes;

                int nus3OutputCount = Generic.Nus3BankExtractEmbedded ? nus3ExtractableCount : nus3WavOutputCount;
                if (nus3OutputCount <= 0)
                {
                    MessageBox.Show(this, "No decodable RIFF/WAVE PCM, ATRAC3, ATRAC9, or IVAG subfiles were found in the selected NUS3/NUB2 file(s).", Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    ResetStatus();
                    return;
                }

                if (!PrepareNus3BankDecodeFolder(manual, nus3OutputCount))
                {
                    ResetStatus();
                    return;
                }
            }

            toolStripStatusLabel_Status.Text = Generic.Nus3BankExtractEmbedded ? "Extracting..." : "Decoding...";

            if (Common.Generic.Nus3BankDecodeToFolder)
            {
            }
            else if (Common.Generic.OpenFilePaths.Length == 1) // 単一ファイル
            {
                switch (manual)
                {
                    case true: // 固定場所に保存
                        {
                            FileInfo fi = new(Generic.OpenFilePaths[0]);
                            string suffix = "";
                            switch (bool.Parse(Config.Entry["Save_IsSubfolder"].Value))
                            {
                                case true:
                                    {
                                        if (Config.Entry["Save_Subfolder_Suffix"].Value != "")
                                        {
                                            suffix = Config.Entry["Save_Subfolder_Suffix"].Value;
                                        }
                                        if (suffix != "")
                                        {
                                            if (!Directory.Exists(Config.Entry["Save_Isfolder"].Value + @"\" + suffix))
                                            {
                                                Directory.CreateDirectory(Config.Entry["Save_Isfolder"].Value + @"\" + suffix);
                                            }
                                        }

                                        Generic.SavePath = Config.Entry["Save_Isfolder"].Value + @"\" + suffix + @"\" + fi.Name.Replace(fi.Extension, "") + ".wav";
                                        Generic.ProgressMax = 1;
                                        break;
                                    }
                                case false:
                                    {
                                        Generic.SavePath = Config.Entry["Save_Isfolder"].Value + @"\" + fi.Name.Replace(fi.Extension, "") + ".wav";
                                        Generic.ProgressMax = 1;
                                        break;
                                    }
                            }
                            break;
                        }
                    case false: // 通常保存
                        {
                            SaveFileDialog sfd = new()
                            {
                                FileName = Common.Utils.SFDRandomNumber(),
                                InitialDirectory = "",
                                Filter = Localization.WAVEFilter,
                                FilterIndex = 1,
                                Title = Localization.SaveDialogTitle,
                                OverwritePrompt = true,
                                RestoreDirectory = true
                            };
                            if (sfd.ShowDialog() == DialogResult.OK)
                            {
                                Common.Generic.SavePath = sfd.FileName;
                                Common.Generic.ProgressMax = 1;
                            }
                            else // Cancelled
                            {
                                ResetStatus();
                                return;
                            }
                            break;
                        }
                }


            }
            else // 複数ファイル
            {
                switch (manual)
                {
                    case true: // 固定場所に保存
                        {
                            string suffix = "";
                            switch (bool.Parse(Config.Entry["Save_IsSubfolder"].Value))
                            {
                                case true:
                                    {
                                        if (Config.Entry["Save_Subfolder_Suffix"].Value != "")
                                        {
                                            suffix = Config.Entry["Save_Subfolder_Suffix"].Value;
                                        }
                                        if (suffix != "")
                                        {
                                            if (!Directory.Exists(Config.Entry["Save_Isfolder"].Value + @"\" + suffix))
                                            {
                                                Directory.CreateDirectory(Config.Entry["Save_Isfolder"].Value + @"\" + suffix);
                                            }
                                        }

                                        Generic.FolderSavePath = Config.Entry["Save_Isfolder"].Value + @"\" + suffix;
                                        Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
                                        break;
                                    }
                                case false:
                                    {
                                        Generic.FolderSavePath = Config.Entry["Save_Isfolder"].Value;
                                        Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
                                        break;
                                    }
                            }
                            break;
                        }
                    case false: // 通常保存
                        {
                            FolderBrowserDialog fbd = new()
                            {
                                Description = Localization.FolderSaveDialogTitle,
                                RootFolder = Environment.SpecialFolder.MyDocuments,
                                SelectedPath = @"",
                            };
                            if (fbd.ShowDialog() == DialogResult.OK)
                            {
                                Common.Generic.FolderSavePath = fbd.SelectedPath;
                                Common.Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
                            }
                            else // Cancelled
                            {
                                ResetStatus();
                                return;
                            }
                            break;
                        }
                }

            }

            Common.Generic.ProcessFlag = Constants.ProcessType.Decode;

            FormProgress formProgress = new FormProgress();
            formProgress.ShowDialog(this);
            formProgress.Dispose();

            if (Common.Generic.Result == false || Generic.cts.IsCancellationRequested)
            {
                ShowConversionFailure(encoding: false);
                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                ResetStatus();
                return;
            }
            else
            {
                if (Common.Generic.Nus3BankDecodeToFolder)
                {
                    Common.Generic.cts.Dispose();
                    int moved = MoveTempNus3BankOutputsToFolder(Common.Generic.FolderSavePath);
                    Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");

                    if (moved > 0)
                    {
                        MessageBox.Show(this, string.Format(Localization.DecodeSuccessCaption + "\nSuccess: {0} Files", moved), Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Utils.ShowFolder(Common.Generic.FolderSavePath, Utils.GetBool("ShowFolder", true));
                    }
                    else
                    {
                        MessageBox.Show(this, Localization.DecodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    ResetStatus();
                    return;
                }

                if (Common.Generic.OpenFilePaths.Length == 1) // 単一
                {
                    FileInfo fi = new(Common.Generic.SavePath);
                    Common.Generic.cts.Dispose();
                    if (File.Exists(Directory.GetCurrentDirectory() + @"\_temp\" + fi.Name))
                    {
                        PublishConvertedFile(Path.Combine(Directory.GetCurrentDirectory(), "_temp", fi.Name), fi.FullName);
                        if (File.Exists(Common.Generic.SavePath))
                        {
                            if (fi.Length != 0) // OK
                            {
                                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                MessageBox.Show(this, Localization.DecodeSuccessCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                                Utils.ShowFolder(Common.Generic.SavePath, Utils.GetBool("ShowFolder", true));
                                ResetStatus();
                                return;
                            }
                            else // Error
                            {
                                File.Delete(Common.Generic.SavePath);
                                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                MessageBox.Show(this, string.Format("{0}\n\nLog: {1}", Localization.DecodeErrorCaption, Common.Utils.LogSplit(Common.Generic.Log)), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                                ResetStatus();
                                return;
                            }
                        }
                        else // Exception
                        {
                            Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                            MessageBox.Show(this, Localization.DecodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            ResetStatus();
                            return;
                        }
                    }
                    else // Exception
                    {
                        Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                        MessageBox.Show(this, Localization.DecodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        ResetStatus();
                        return;
                    }
                }
                else // 複数
                {
                    Common.Generic.cts.Dispose();
                    MoveDecodedTempOutputsToFolder();
                    return;
                }
            }
        }

        private void MoveDecodedTempOutputsToFolder(string[]? previewFiles = null)
        {
            string tempDirectory = Path.Combine(Directory.GetCurrentDirectory(), "_temp");
            bool preserveFolders = Utils.GetBool("Save_NestFolderSource", false) && Generic.IsLoadFolder;
            int accepted = 0;
            int errors = 0;

            for (int i = 0; i < Generic.OpenFilePaths.Length; i++)
            {
                string inputPath = Generic.OpenFilePaths[i];
                InputJob job = Generic.InputJobs.Count == Generic.OpenFilePaths.Length
                    ? Generic.InputJobs[i]
                    : new InputJob
                    {
                        Index = i,
                        OriginPath = inputPath,
                        WorkPath = inputPath,
                        RelativePath = Path.GetFileName(inputPath),
                        DisplayName = Path.GetFileName(inputPath)
                    };
                string extension = previewFiles != null && !Generic.IsWalkmanOmaInput ? ".ata" : ".wav";
                string tempOutput = Utils.MakeTempUniquePath(tempDirectory, job.OriginPath, i, extension);
                if (previewFiles != null && previewFiles.Length == Generic.OpenFilePaths.Length)
                    tempOutput = previewFiles[i];

                if (!File.Exists(tempOutput) || new FileInfo(tempOutput).Length == 0)
                {
                    DebugWarn($"[Decode] Expected temporary output was not found. path={tempOutput}");
                    errors++;
                    continue;
                }

                try
                {
                    string destinationDirectory = preserveFolders
                        ? Utils.GetSafeNestedOutputDirectory(Generic.FolderSavePath, job)
                        : Path.GetFullPath(Generic.FolderSavePath);
                    Directory.CreateDirectory(destinationDirectory);

                    string desiredPath = Path.Combine(
                        destinationDirectory,
                        Path.GetFileNameWithoutExtension(job.OriginPath) + ".wav");
                    string destinationPath = Utils.MakeNonCollidingPath(desiredPath);
                    File.Move(tempOutput, destinationPath);

                    if (File.Exists(destinationPath) && new FileInfo(destinationPath).Length > 0)
                        accepted++;
                    else
                        errors++;
                }
                catch (Exception ex)
                {
                    DebugError($"[Decode] Failed to move output. input={inputPath}, error={ex}");
                    errors++;
                }
            }

            Common.Utils.DeleteDirectoryFiles(tempDirectory);
            if (accepted > 0 && errors == 0)
            {
                MessageBox.Show(this, Localization.DecodeSuccessCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (accepted > 0)
            {
                MessageBox.Show(this, Localization.DecodePartialCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                MessageBox.Show(this, Localization.DecodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            if (accepted > 0)
                Utils.ShowFolder(Generic.FolderSavePath, Utils.GetBool("ShowFolder", true));
            ResetStatus();
        }

        /// <summary>
        /// Encode ATRAC File(s).
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Button_Encode_Click(object sender, EventArgs e) => RunFileConversion(EncodeSelection);

        private void EncodeSelection()
        {
            if (Generic.OpenFilePaths.Any(AtracPcmPipeline.IsDsd) && !FfmpegUi.EnsureAvailable(this)) return;
            Config.Load(xmlpath);
            bool lpc = bool.Parse(Config.Entry["LPC_Create"].Value);
            bool manual = bool.Parse(Config.Entry["Save_IsManual"].Value);
            bool iseveryfmt = bool.Parse(Config.Entry["Walkman_EveryFmt"].Value);
            bool atracencsource = bool.Parse(Config.Entry["ATRACEncodeSource"].Value);
            Common.Generic.lpcreate = !Generic.IsMiniDisc && !Generic.IsWalkman && lpc;

            if (Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.SP && !File.Exists(Generic.ATRAC1tool))
            {
                MessageBox.Show(
                    this,
                    "MiniDisc SP requires 'res\\atracdenc.exe'. Rebuild or reinstall the application to restore this file.",
                    Localization.MSGBoxErrorCaption,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (Common.Generic.Nus3BankEncodeOutput && Common.Generic.OpenFilePaths.Length > 1)
            {
                if (!ShowNus3BankMultiEncodeSettings())
                {
                    return;
                }
            }

            if (Generic.ATRACFlag == 1 &&
                !(Generic.Nus3BankEncodeOutput && Generic.OpenFilePaths.Length > 1))
            {
                if (Utils.CheckATRACFormatError(FormLPC.FormLPCInstance.SampleRate))
                {
                    MessageBox.Show(this, Localization.UnsupportedFormatErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            if (Common.Generic.ATRACFlag == 0 || Common.Generic.ATRACFlag == 1 || Generic.ATRACFlag == 2)
            {
                if (!Generic.IsMiniDisc &&
                    (string.IsNullOrWhiteSpace(Generic.EncodeParamAT3) ||
                     string.IsNullOrWhiteSpace(Generic.EncodeParamAT9) ||
                     string.IsNullOrWhiteSpace(Generic.EncodeParamWalkman)))
                {
                    // Param Error
                    MessageBox.Show(this, Localization.SettingsErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                else // OK
                {
                    ActivateOrDeactivateLPC(false);

                    if (atracencsource && Generic.IsATRAC)
                    {
                        uint error = 0;
                        Generic.ATRACEncodeSourceTempPath = Directory.CreateDirectory(
                            Path.Combine(Directory.GetCurrentDirectory(), "_ATRACEnc" + Utils.SFDRandomNumber())).FullName;

                        var jobsByPath = IndexAtracEncodeSourceJobs();
                        var paths = new string[Generic.pATRACOpenFilePaths.Length];
                        for (int i = 0; i < Generic.pATRACOpenFilePaths.Length; i++)
                        {
                            string path = Generic.pATRACOpenFilePaths[i];
                            string workPath = Path.Combine(Generic.ATRACEncodeSourceTempPath, Path.ChangeExtension(Path.GetFileName(path), ".wav"));
                            File.Move(path, workPath);
                            if (File.Exists(workPath))
                            {
                                paths[i] = workPath;
                                if (jobsByPath.TryGetValue(path, out var job))
                                    job.WorkPath = workPath;
                                else if (i < Generic.InputJobs.Count)
                                    Generic.InputJobs[i].WorkPath = workPath;
                            }
                            else
                            {
                                error++;
                            }
                        }
                        if (error != 0)
                        {
                            MessageBox.Show(this, string.Format(Localization.UnExpectedCaption, "File move failed. [" + error + " Files]"), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                        Generic.pATRACOpenFilePaths = paths;
                    }
                    Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");

                    toolStripStatusLabel_Status.ForeColor = Color.FromArgb(0, 0, 0, 0);
                    toolStripStatusLabel_Status.Text = "Encoding...";

                    if (Common.Generic.OpenFilePaths.Length == 1)
                    {
                        if (manual != true) // 通常保存
                        {
                            switch (Common.Generic.ATRACFlag)
                            {
                                case 0:
                                    {
                                        bool miniDiscSp = Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.SP;
                                        string outputExtension = miniDiscSp ? ".aea" : ".at3";
                                        SaveFileDialog sfd = new()
                                        {
                                            FileName = Common.Utils.SFDRandomNumber(),
                                            InitialDirectory = "",
                                            Filter = miniDiscSp
                                                ? "MiniDisc SP / ATRAC1 (*.aea)|*.aea;"
                                                : AddNus3BankSaveFilter(Localization.AT3Filter, includeNub2: true),
                                            FilterIndex = 1,
                                            Title = Localization.SaveDialogTitle,
                                            OverwritePrompt = true,
                                            RestoreDirectory = true
                                        };
                                        if (sfd.ShowDialog() == DialogResult.OK)
                                        {
                                            Common.Generic.SavePath = miniDiscSp
                                                ? Path.ChangeExtension(sfd.FileName, outputExtension)
                                                : EnsureAtracSaveExtension(sfd.FileName, sfd.FilterIndex, outputExtension);
                                            Common.Generic.ProgressMax = 1;
                                        }
                                        else // Cancelled
                                        {
                                            ResetStatus();
                                            return;
                                        }
                                        break;
                                    }
                                case 1:
                                    {
                                        SaveFileDialog sfd = new()
                                        {
                                            FileName = Common.Utils.SFDRandomNumber(),
                                            InitialDirectory = "",
                                            Filter = AddNus3BankSaveFilter(Localization.AT9Filter),
                                            FilterIndex = Common.Generic.Nus3BankEncodeOutput ? 2 : 1,
                                            Title = Localization.SaveDialogTitle,
                                            OverwritePrompt = true,
                                            RestoreDirectory = true
                                        };
                                        if (sfd.ShowDialog() == DialogResult.OK)
                                        {
                                            Common.Generic.SavePath = EnsureAtracSaveExtension(sfd.FileName, sfd.FilterIndex, ".at9");
                                            Common.Generic.ProgressMax = 1;
                                        }
                                        else // Cancelled
                                        {
                                            ResetStatus();
                                            return;
                                        }
                                        break;
                                    }
                                case 2:
                                    {
                                        if (!PrepareWalkmanEncodeOutputFormat(iseveryfmt))
                                        {
                                            ResetStatus();
                                            return;
                                        }

                                        SaveFileDialog sfd = new()
                                        {
                                            FileName = Common.Utils.SFDRandomNumber(),
                                            InitialDirectory = "",
                                            Filter = Common.Generic.WalkmanEveryFilter,
                                            FilterIndex = 1,
                                            DefaultExt = Common.Generic.WalkmanMultiConvExt.TrimStart('.'),
                                            AddExtension = true,
                                            Title = Localization.SaveDialogTitle,
                                            OverwritePrompt = true,
                                            RestoreDirectory = true
                                        };
                                        if (sfd.ShowDialog() == DialogResult.OK)
                                        {
                                            Common.Generic.SavePath = Path.ChangeExtension(
                                                sfd.FileName,
                                                Common.Generic.WalkmanMultiConvExt);
                                            Common.Generic.ProgressMax = 1;
                                        }
                                        else // Cancelled
                                        {
                                            ResetStatus();
                                            return;
                                        }
                                        break;
                                    }
                            }
                        }
                        else // 固定場所に保存
                        {
                            if (Generic.ATRACFlag == 2 && !PrepareWalkmanEncodeOutputFormat(iseveryfmt))
                            {
                                ResetStatus();
                                return;
                            }

                            FileInfo fi = new(Common.Generic.OpenFilePaths[0]);
                            string suffix = "";
                            switch (bool.Parse(Config.Entry["Save_IsSubfolder"].Value))
                            {
                                case true:
                                    {
                                        if (Config.Entry["Save_Subfolder_Suffix"].Value != "")
                                        {
                                            suffix = Config.Entry["Save_Subfolder_Suffix"].Value;
                                        }
                                        if (suffix != "")
                                        {
                                            if (!Directory.Exists(Config.Entry["Save_Isfolder"].Value + @"\" + suffix))
                                            {
                                                Directory.CreateDirectory(Config.Entry["Save_Isfolder"].Value + @"\" + suffix);
                                            }
                                        }

                                        switch (Generic.ATRACFlag)
                                        {
                                            case 0:
                                                {
                                                    string ext = Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.SP ? ".aea" : ".at3";
                                                    Generic.SavePath = Config.Entry["Save_Isfolder"].Value + @"\" + suffix + @"\" + fi.Name.Replace(fi.Extension, "") + ext;
                                                }
                                                Generic.ProgressMax = 1;
                                                break;
                                            case 1:
                                                {
                                                    string ext = Generic.Nus3BankEncodeOutput ? ".nus3bank" : ".at9";
                                                    Generic.SavePath = Config.Entry["Save_Isfolder"].Value + @"\" + suffix + @"\" + fi.Name.Replace(fi.Extension, "") + ext;
                                                    Generic.ProgressMax = 1;
                                                    break;
                                                }
                                            case 2:
                                                {
                                                    string ext = Generic.WalkmanMultiConvExt;
                                                    string outputPath = Path.Combine(
                                                        Config.Entry["Save_Isfolder"].Value,
                                                        suffix,
                                                        Path.GetFileNameWithoutExtension(fi.Name) + ext);
                                                    Generic.SavePath = outputPath;
                                                    Generic.ProgressMax = 1;
                                                    break;
                                                }
                                        }
                                        break;
                                    }
                                case false:
                                    {
                                        switch (Generic.ATRACFlag)
                                        {
                                            case 0:
                                                {
                                                    string ext = Generic.IsMiniDisc && Generic.MiniDiscEncodeMode == Constants.MiniDiscMode.SP ? ".aea" : ".at3";
                                                    Generic.SavePath = Config.Entry["Save_Isfolder"].Value + @"\" + fi.Name.Replace(fi.Extension, "") + ext;
                                                }
                                                Generic.ProgressMax = 1;
                                                break;
                                            case 1:
                                                {
                                                    string ext = Generic.Nus3BankEncodeOutput ? ".nus3bank" : ".at9";
                                                    Generic.SavePath = Config.Entry["Save_Isfolder"].Value + @"\" + fi.Name.Replace(fi.Extension, "") + ext;
                                                    Generic.ProgressMax = 1;
                                                    break;
                                                }
                                            case 2:
                                                {
                                                    string outputPath = Path.Combine(
                                                        Config.Entry["Save_Isfolder"].Value,
                                                        Path.GetFileNameWithoutExtension(fi.Name) + Generic.WalkmanMultiConvExt);
                                                    Generic.SavePath = outputPath;
                                                    Generic.ProgressMax = 1;
                                                    break;
                                                }
                                        }
                                        break;
                                    }
                            }
                        }

                    }
                    else // 複数のファイル
                    {
                        if (!Generic.IsMiniDisc && !Generic.IsWalkman &&
                            (bool.Parse(Config.Entry["ATRAC3_LoopPoint"].Value) || bool.Parse(Config.Entry["ATRAC9_LoopPoint"].Value)))
                        {
                            MessageBox.Show(this, Localization.MultipleLoopPointErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            ResetStatus();
                            return;
                        }
                        if (Common.Generic.Nus3BankEncodeOutput)
                        {
                            if (!PrepareNus3BankMultiEncodeSavePath(manual))
                            {
                                ResetStatus();
                                return;
                            }
                        }
                        else if (manual != true) // 通常保存
                        {
                            FolderBrowserDialog fbd = new()
                            {
                                Description = Localization.FolderSaveDialogTitle,
                                RootFolder = Environment.SpecialFolder.MyDocuments,
                                SelectedPath = @"",
                            };
                            if (fbd.ShowDialog() == DialogResult.OK)
                            {
                                Common.Generic.FolderSavePath = fbd.SelectedPath;

                                if (Generic.ATRACFlag == 2) // Walkman
                                {
                                    if (!PrepareWalkmanEncodeOutputFormat(iseveryfmt))
                                    {
                                        ResetStatus();
                                        return;
                                    }
                                }

                                Common.Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
                            }
                            else // Cancelled
                            {
                                ResetStatus();
                                return;
                            }
                        }
                        else // 固定場所に保存
                        {
                            if (Generic.ATRACFlag == 2 && !PrepareWalkmanEncodeOutputFormat(iseveryfmt))
                            {
                                ResetStatus();
                                return;
                            }

                            string suffix = "";
                            switch (bool.Parse(Config.Entry["Save_IsSubfolder"].Value))
                            {
                                case true:
                                    {
                                        if (Config.Entry["Save_Subfolder_Suffix"].Value != "")
                                        {
                                            suffix = Config.Entry["Save_Subfolder_Suffix"].Value;
                                        }
                                        if (suffix != "")
                                        {
                                            if (!Directory.Exists(Config.Entry["Save_Isfolder"].Value + @"\" + suffix))
                                            {
                                                Directory.CreateDirectory(Config.Entry["Save_Isfolder"].Value + @"\" + suffix);
                                            }
                                        }

                                        Generic.FolderSavePath = Config.Entry["Save_Isfolder"].Value + @"\" + suffix;
                                        Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
                                        break;
                                    }
                                case false:
                                    {
                                        Generic.FolderSavePath = Config.Entry["Save_Isfolder"].Value;
                                        Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
                                        break;
                                    }
                            }

                        }

                    }

                    Common.Generic.ProcessFlag = Constants.ProcessType.Encode;

                    FormProgress formProgress = new FormProgress();
                    formProgress.ShowDialog(this);
                    formProgress.Dispose();

                    if (Common.Generic.lpcreatev2 != false)
                    {
                        Config.Entry["ATRAC3_LoopPoint"].Value = "false";
                        Config.Entry["ATRAC3_LoopStart_Samples"].Value = "";
                        Config.Entry["ATRAC3_LoopEnd_Samples"].Value = "";
                        Config.Entry["ATRAC9_LoopPoint"].Value = "false";
                        Config.Entry["ATRAC9_LoopStart_Samples"].Value = "";
                        Config.Entry["ATRAC9_LoopEnd_Samples"].Value = "";
                        Config.Save(xmlpath);
                        Generic.LPCSuffix = string.Empty;
                        Common.Generic.lpcreatev2 = false;
                    }

                    if (Common.Generic.Result == false || Generic.cts.IsCancellationRequested)
                    {
                        ShowConversionFailure(encoding: true);
                        Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                        ResetStatus();
                        return;
                    }
                    else
                    {
                        if (Common.Generic.OpenFilePaths.Length == 1) // 単一
                        {
                            FileInfo fi = new(Common.Generic.SavePath);
                            Common.Generic.cts.Dispose();
                            if (File.Exists(Directory.GetCurrentDirectory() + @"\_temp\" + fi.Name))
                            {
                                PublishConvertedFile(Path.Combine(Directory.GetCurrentDirectory(), "_temp", fi.Name), fi.FullName);
                                if (File.Exists(Common.Generic.SavePath))
                                {
                                    if (fi.Length != 0) // OK
                                    {
                                        Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                        MessageBox.Show(this, Localization.EncodeSuccessCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                                        Utils.ShowFolder(Common.Generic.SavePath, Utils.GetBool("ShowFolder", true));
                                        ResetStatus();
                                        return;
                                    }
                                    else // Error
                                    {
                                        File.Delete(Common.Generic.SavePath);
                                        Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                        MessageBox.Show(this, string.Format("{0}\n\nLog: {1}", Localization.EncodeErrorCaption, Common.Utils.LogSplit(Common.Generic.Log)), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        ResetStatus();
                                        return;
                                    }
                                }
                                else // Exception
                                {
                                    Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                    MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    ResetStatus();
                                    return;
                                }
                            }
                            else // Exception
                            {
                                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                                ResetStatus();
                                return;
                            }
                        }
                        else // 複数
                        {
                            Common.Generic.cts.Dispose();

                            if (Common.Generic.Nus3BankEncodeOutput)
                            {
                                string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");
                                FileInfo fi = new(Common.Generic.SavePath);
                                string tempOut = Path.Combine(tempDir, fi.Name);

                                try
                                {
                                    if (!File.Exists(tempOut))
                                        throw new FileNotFoundException(tempOut);

                                    string? destDir = Path.GetDirectoryName(Common.Generic.SavePath);
                                    if (!string.IsNullOrWhiteSpace(destDir) && !Directory.Exists(destDir))
                                        Directory.CreateDirectory(destDir);

                                    PublishConvertedFile(tempOut, fi.FullName);
                                    if (File.Exists(Common.Generic.SavePath) && new FileInfo(Common.Generic.SavePath).Length > 0)
                                    {
                                        Common.Utils.DeleteDirectoryFiles(tempDir);
                                        MessageBox.Show(this, Localization.EncodeSuccessCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                                        Utils.ShowFolder(Common.Generic.SavePath, Utils.GetBool("ShowFolder", true));
                                        ResetStatus();
                                        return;
                                    }
                                }
                                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                                {
                                    DebugError($"[Encode] Bank output failed: {ex}");
                                }

                                Common.Utils.DeleteDirectoryFiles(tempDir);
                                MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                                ResetStatus();
                                return;
                            }

                            if (Utils.GetBool("Save_NestFolderSource", false) && Generic.IsLoadFolder) // ネスト保存
                            {
                                string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");
                                int accept = 0, error = 0;

                                var jobs = Common.Generic.InputJobs;
                                if (jobs == null || jobs.Count == 0)
                                {
                                    Common.Utils.DeleteDirectoryFiles(tempDir);
                                    MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption,
                                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    ResetStatus();
                                    return;
                                }

                                for (int i = 0; i < jobs.Count; i++)
                                {
                                    var job = jobs[i];

                                    // temp 側の実ファイル名（__0000 等の一意 suffix を含む）
                                    string tempOut = Common.Utils.MakeTempUniquePath(
                                        tempDir,
                                        job.OriginPath,
                                        i,
                                        Common.Generic.ATRACExt);

                                    if (!File.Exists(tempOut))
                                    {
                                        error++;
                                        continue;
                                    }

                                    // 入力ルートからの相対ディレクトリを安全に再現する。
                                    string destDir = Utils.GetSafeNestedOutputDirectory(Common.Generic.FolderSavePath, job);

                                    if (!Directory.Exists(destDir))
                                        Directory.CreateDirectory(destDir);

                                    // 保存先ファイル名（ハッシュ無しで、元ファイル名ベース）
                                    string baseName = Path.GetFileNameWithoutExtension(job.OriginPath);
                                    string destPath = Utils.MakeUniqueDestPath(destDir, baseName, Common.Generic.ATRACExt);

                                    try
                                    {
                                        File.Move(tempOut, destPath);

                                        // 0 byte は失敗扱いで削除
                                        var fi2 = new FileInfo(destPath);
                                        if (fi2.Length == 0)
                                        {
                                            File.Delete(destPath);
                                            error++;
                                            continue;
                                        }

                                        accept++;
                                    }
                                    catch
                                    {
                                        error++;
                                    }
                                }

                                // temp 掃除
                                Common.Utils.DeleteDirectoryFiles(tempDir);

                                // 旧コードは「出力ファイル数==入力数」を条件にしていましたが、
                                // ネスト＋衝突回避(連番)だと数一致に意味が薄いので accept/error で通知します
                                if (accept > 0 && error == 0)
                                {
                                    MessageBox.Show(this, Localization.EncodeSuccessCaption, Localization.MSGBoxSuccessCaption,
                                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                                }
                                else if (accept > 0 && error > 0)
                                {
                                    MessageBox.Show(this, Localization.EncodePartialCaption, Localization.MSGBoxWarningCaption,
                                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                                else
                                {
                                    MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption,
                                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                                }

                                Utils.ShowFolder(Common.Generic.FolderSavePath, Utils.GetBool("ShowFolder", true));
                                ResetStatus();
                                return;
                            }
                            else // オプション無効
                            {
                                // ★InputJobs を正とする
                                var jobs = Common.Generic.InputJobs;
                                if (jobs == null || jobs.Count == 0)
                                {
                                    Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                    MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption,
                                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    ResetStatus();
                                    return;
                                }

                                for (int i = 0; i < jobs.Count; i++)
                                {
                                    var job = jobs[i];

                                    // temp 側の “実際の出力ファイル名” を、FormProgress と同じ規則で作る
                                    // ※あなたの実装で out が "__0000" になる以上、ここも同じにする必要があります
                                    string tempOut = Common.Utils.MakeTempUniquePath(
                                        Directory.GetCurrentDirectory() + @"\_temp",
                                        job.OriginPath,
                                        i,
                                        Common.Generic.ATRACExt);

                                    if (!File.Exists(tempOut) || new FileInfo(tempOut).Length == 0)
                                    {
                                        // ここで見つからないなら、FormProgress で使っている outPath 規則と不一致
                                        Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                        MessageBox.Show(this, Localization.EncodeErrorCaption, Localization.MSGBoxErrorCaption,
                                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        ResetStatus();
                                        return;
                                    }

                                    // 最終保存名は “元ファイル名（suffix無し）” を基本にする
                                    string baseName = Path.GetFileNameWithoutExtension(job.OriginPath) + Common.Generic.ATRACExt;
                                    string destOut = Path.Combine(Common.Generic.FolderSavePath, baseName);

                                    // 同名衝突時は連番
                                    destOut = Common.Utils.MakeNonCollidingPath(destOut);

                                    File.Move(tempOut, destOut);
                                }

                                // ここまで来たら成功扱い
                                Common.Utils.DeleteDirectoryFiles(Directory.GetCurrentDirectory() + @"\_temp");
                                MessageBox.Show(this, Localization.EncodeSuccessCaption, Localization.MSGBoxSuccessCaption,
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                                Utils.ShowFolder(Common.Generic.FolderSavePath, Utils.GetBool("ShowFolder", true));
                                ResetStatus();
                                return;
                            }

                        }
                    }
                }
            }
            else
            {
                // Select Error
                MessageBox.Show(this, Localization.EncodemethodErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

        }

        /// <summary>
        /// 詳細設定ダイアログ
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void PreferencesMToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var previous = ReadPlaybackSettings();
            using var preferences = new FormPreferencesSettings();
            preferences.ShowDialog(this);

            if (Generic.IsConfigError)
            {
                MessageBox.Show(this, "The configuration file is corrupt. Delete the configuration file and restart the application.", Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                File.Delete(Common.xmlpath);
                Program.RestartCurrentApplication();
                return;
            }

            UpdateConversionButtonText();

            if (Generic.OpenFilePaths == null || previous == ReadPlaybackSettings()) return;
            ActivateOrDeactivateLPC(false);
            ActivateOrDeactivateLPC(true);
            CheckLPCException();
        }

        // Compare typed values so formatting differences never restart playback.
        private static (bool Smooth, int Method, int MultiMethod, bool ForceMulti,
            int BuffersIndex, int Buffers, int LatencyIndex, int Latency,
            int SharedIndex, int Shared, int ExclusiveIndex, int Exclusive) ReadPlaybackSettings() =>
            (Utils.GetBool("SmoothSamples"), Utils.GetInt("LPCPlaybackMethod"),
             Utils.GetInt("LPCMultipleStreamPlaybackMethod"), Utils.GetBool("LPCMultipleStreamAlwaysWASAPIorASIO", true),
             Utils.GetInt("DirectSoundBuffers"), Utils.GetInt("DirectSoundBuffersValue"),
             Utils.GetInt("DirectSoundLatency"), Utils.GetInt("DirectSoundLatencyValue"),
             Utils.GetInt("WASAPILatencyShared"), Utils.GetInt("WASAPILatencySharedValue"),
             Utils.GetInt("WASAPILatencyExclusived"), Utils.GetInt("WASAPILatencyExclusivedValue"));

        /// <summary>
        /// ファイルを読み込んだ際のボタン等の動作
        /// </summary>
        private void ReadStatus()
        {
            AllowDrop = false;
            toolStripStatusLabel_Status.Text = Localization.ReadyCaption;
            toolStripStatusLabel_Status.ForeColor = Color.Green;
            label_NotReaded.Visible = false;
            label_File.Visible = true;
            label_Format.Visible = true;
            label_Size.Visible = true;
            label_Filepath.Visible = true;
            label_Sizetxt.Visible = true;
            label_Formattxt.Visible = true;
        }

        /// <summary>
        /// ファイルを閉じたときにUIや変数をリセットする
        /// </summary>
        private static bool IsAtracInputExtension(string extension)
        {
            string ext = (extension ?? string.Empty).ToUpperInvariant();
            return ext == ".AT3" || ext == ".AT9" || ext == ".AEA" || ext == ".OMA" || ext == ".NUS3BANK" || ext == ".NUB2";
        }





        private void ClearLoadedLoopState()
        {
            Generic.IsATRACLooped = false;
            textBox_LoopStart.Text = string.Empty;
            textBox_LoopEnd.Text = string.Empty;
        }

        private void ReadSingleAtracMetadataForLoad(string path, sbyte atracFlag)
        {
            Generic.ReadedATRACFlag = atracFlag;
            ClearLoadedLoopState();

            if (!Utils.ReadMetadatas(path, Generic.ATRACMetadataBuffers))
            {
                DebugWarn($"[ATRAC] Metadata read skipped or failed. path={path}");
                return;
            }

            int[] loop = new int[2];
            if (Utils.GetATRACLooped(Generic.ATRACMetadataBuffers, loop))
            {
                Generic.IsATRACLooped = true;
                textBox_LoopStart.Text = loop[0].ToString();
                textBox_LoopEnd.Text = loop[1].ToString();
                DebugInfo($"[ATRAC] Loop metadata applied. path={path}, start={loop[0]}, end={loop[1]}");
                SelectLoopCompatibleAtracEncodeMethod(atracFlag);
            }
        }

        private void ReadMultipleAtracMetadataForLoad(string[] paths, sbyte atracFlag)
        {
            Generic.ReadedATRACFlag = atracFlag;
            ClearLoadedLoopState();

            // OpenLegacyInputFiles already allocated the per-file arrays for this selection.
            int[] metadata = new int[3];
            int[] loop = new int[2];
            int[] firstLoop = new int[2];
            bool hasFirstLoop = false;

            for (int i = 0; i < paths.Length; i++)
            {
                string path = paths[i];
                if (!Utils.ReadMetadatas(path, metadata))
                {
                    DebugWarn($"[ATRAC] Metadata read skipped or failed. index={i}, path={path}");
                    continue;
                }

                Generic.ATRACMultiMetadataBuffer[i, 0] = metadata[0];
                Generic.ATRACMultiMetadataBuffer[i, 1] = metadata[1];
                Generic.ATRACMultiMetadataBuffer[i, 2] = metadata[2];

                if (!Utils.GetATRACLooped(metadata, loop))
                    continue;

                Generic.MultipleLoopStarts[i] = loop[0];
                Generic.MultipleLoopEnds[i] = loop[1];
                Generic.MultipleFilesLoopOKFlags[i] = true;

                if (!hasFirstLoop)
                {
                    firstLoop[0] = loop[0];
                    firstLoop[1] = loop[1];
                    hasFirstLoop = true;
                }
            }

            if (hasFirstLoop)
            {
                Generic.IsATRACLooped = true;
                textBox_LoopStart.Text = firstLoop[0].ToString();
                textBox_LoopEnd.Text = firstLoop[1].ToString();
                DebugInfo($"[ATRAC] First valid loop metadata applied. start={firstLoop[0]}, end={firstLoop[1]}");
                SelectLoopCompatibleAtracEncodeMethod(atracFlag);
            }
        }

        private void SelectLoopCompatibleAtracEncodeMethod(sbyte atracFlag)
        {
            if (!Generic.IsATRACLooped || atracFlag is not (0 or 1))
                return;

            bool nusSoundSelected = Generic.Nus3BankEncodeOutput ||
                nus3bankToolStripMenuItem?.Checked == true ||
                Utils.GetInt("ToolStrip", 65535) == 3;
            if (nusSoundSelected)
            {
                DebugInfo($"[ATRAC] Automatic loop-compatible method selection skipped because NUSound is selected. atracFlag={atracFlag}");
                return;
            }

            ClearMiniDiscEncodeSelection();
            SetNus3BankEncodeOutput(false);
            Generic.ATRACFlag = atracFlag;
            aTRAC3ATRAC3ToolStripMenuItem.Checked = atracFlag == 0;
            aTRAC9ToolStripMenuItem.Checked = atracFlag == 1;
            walkmanToolStripMenuItem.Checked = false;
            toolStripDropDownButton_EF.Text = atracFlag == 0
                ? "ATRAC3 / ATRAC3+"
                : "ATRAC9";
            EncodeMethodIsATRAC(true);

            Config.Entry["ToolStrip"].Value = atracFlag.ToString();
            Config.Save(xmlpath);
            DebugInfo($"[ATRAC] A loop-compatible encoding method was selected automatically. atracFlag={atracFlag}");
        }

        private static bool HasNus3BankInputs()
        {
            return Generic.OpenFilePaths != null && Generic.OpenFilePaths.Any(Nus3BankFile.HasNus3BankExtension);
        }

        private static (int Extractable, int Decodable) GetNus3BankToneCounts()
        {
            if (Generic.OpenFilePaths == null)
                return (0, 0);

            int extractable = 0, decodable = 0;
            foreach (string path in Generic.OpenFilePaths.Where(Nus3BankFile.HasNus3BankExtension))
            {
                try
                {
                    using Nus3BankFile bank = Nus3BankFile.Load(path);
                    extractable += bank.ExtractableToneCount;
                    decodable += bank.DecodableWaveToneCount;
                }
                catch (Exception ex)
                {
                    DebugWarn("NUS3/NUB2 parse failed: " + path + " / " + ex.Message);
                }
            }

            return (extractable, decodable);
        }

        private int ApplyNus3BankLoopStateToUi(string firstPath)
        {
            var loopStates = ReadNus3BankLoopStates(firstPath, out var primaryCodec);
            Generic.ReadedATRACFlag = primaryCodec switch
            {
                Nus3SubfileCodec.Atrac3 => 0,
                Nus3SubfileCodec.Atrac9 => 1,
                _ => -1,
            };
            int length = Math.Max(loopStates.Count, 1);

            Generic.MultipleLoopStarts = new int[length];
            Generic.MultipleLoopEnds = new int[length];
            Generic.MultipleFilesLoopOKFlags = new bool[length];
            Generic.ATRACMultiMetadataBuffer = new int[length, 3];

            for (int i = 0; i < loopStates.Count; i++)
            {
                var state = loopStates[i];
                Generic.MultipleLoopStarts[i] = state.Start;
                Generic.MultipleLoopEnds[i] = state.End;
                Generic.MultipleFilesLoopOKFlags[i] = state.IsLoopOk;
                Generic.ATRACMultiMetadataBuffer[i, 0] = state.Start;
                Generic.ATRACMultiMetadataBuffer[i, 1] = state.End;
                Generic.ATRACMultiMetadataBuffer[i, 2] = state.SampleRate;
            }

            var firstValidLoop = loopStates.FirstOrDefault(state => state.IsLoopOk && state.End > state.Start);
            if (firstValidLoop.IsLoopOk)
            {
                Generic.IsATRACLooped = true;
                textBox_LoopStart.Text = firstValidLoop.Start.ToString();
                textBox_LoopEnd.Text = firstValidLoop.End.ToString();
                DebugInfo($"NUS3/NUB2 loop state applied. start={firstValidLoop.Start}, end={firstValidLoop.End}");
            }
            else
            {
                Generic.IsATRACLooped = false;
                textBox_LoopStart.Text = string.Empty;
                textBox_LoopEnd.Text = string.Empty;
                DebugWarn("NUS3/NUB2 loop state not found.");
            }
            return loopStates.Count;
        }

        private static List<(int Start, int End, bool IsLoopOk, int SampleRate)> ReadNus3BankLoopStates(
            string firstPath, out Nus3SubfileCodec primaryCodec)
        {
            primaryCodec = Nus3SubfileCodec.Unknown;
            var states = new List<(int Start, int End, bool IsLoopOk, int SampleRate)>();
            if (Generic.OpenFilePaths == null)
                return states;

            bool isAtrac3Ps3 = Utils.GetInt("ATRAC3_Console", 0) == (int)Constants.ATRAC3ConsoleType.PS3;
            foreach (string path in Generic.OpenFilePaths.Where(Nus3BankFile.HasNus3BankExtension))
            {
                try
                {
                    using Nus3BankFile bank = Nus3BankFile.Load(path);
                    if (path == firstPath)
                        primaryCodec = bank.AtracTones.FirstOrDefault()?.Codec ?? Nus3SubfileCodec.Unknown;
                    foreach (Nus3Tone tone in bank.DecodableWaveTones)
                    {
                        if (bank.TryReadToneLoopPoints(tone, isAtrac3Ps3, out int start, out int end, out int sampleRate))
                            states.Add((start, end, true, sampleRate));
                        else
                            states.Add((0, 0, false, 0));
                    }
                }
                catch (Exception ex)
                {
                    DebugWarn("NUS3/NUB2 loop parse failed: " + path + " / " + ex.Message);
                }
            }

            return states;
        }

        private static string AddNus3BankOpenFilter(string filter)
        {
            const string nus3BankFilterName = "NUS3BANK / NUB2 Sound Bank (*.nus3bank;*.nub2)";
            const string nus3BankPattern = "*.nus3bank;*.nub2;";

            if (filter.Contains("*.nus3bank", StringComparison.OrdinalIgnoreCase) &&
                filter.Contains("*.nub2", StringComparison.OrdinalIgnoreCase))
            {
                return filter;
            }

            string[] parts = filter.Split('|');
            if (parts.Length < 2 || parts.Length % 2 != 0)
                return filter + "|" + nus3BankFilterName + "|" + nus3BankPattern;

            List<string> rebuilt = new(parts.Length + 2);
            int lastPairIndex = parts.Length - 2;

            for (int i = 0; i < parts.Length; i += 2)
            {
                if (i == lastPairIndex)
                {
                    rebuilt.Add(nus3BankFilterName);
                    rebuilt.Add(nus3BankPattern);
                    rebuilt.Add(parts[i]);
                    rebuilt.Add(AppendFilterPattern(AppendFilterPattern(parts[i + 1], "*.nus3bank"), "*.nub2"));
                }
                else
                {
                    rebuilt.Add(parts[i]);
                    rebuilt.Add(parts[i + 1]);
                }
            }

            return string.Join("|", rebuilt);
        }

        private static string AddDsdOpenFilter(string filter)
        {
            if (filter.Contains("*.dsf", StringComparison.OrdinalIgnoreCase)) return filter;
            string[] parts = filter.Split('|');
            if (parts.Length >= 2 && parts.Length % 2 == 0)
            {
                parts[^1] = AppendFilterPattern(AppendFilterPattern(parts[^1], "*.dsf"), "*.dff");
                var result = parts.ToList();
                result.InsertRange(result.Count - 2, ["Native DSD (DSF / DFF)", "*.dsf;*.dff"]);
                return string.Join("|", result);
            }
            return filter + "|Native DSD (DSF / DFF)|*.dsf;*.dff";
        }

        private static string AddMiniDiscOpenFilter(string filter)
        {
            const string miniDiscFilterName = "MiniDisc SP / ATRAC1 (*.aea)";
            const string miniDiscPattern = "*.aea;";

            if (filter.Contains("*.aea", StringComparison.OrdinalIgnoreCase))
                return filter;

            string[] parts = filter.Split('|');
            if (parts.Length < 2 || parts.Length % 2 != 0)
                return filter + "|" + miniDiscFilterName + "|" + miniDiscPattern;

            List<string> rebuilt = new(parts.Length + 2);
            int lastPairIndex = parts.Length - 2;
            for (int i = 0; i < parts.Length; i += 2)
            {
                if (i == lastPairIndex)
                {
                    rebuilt.Add(miniDiscFilterName);
                    rebuilt.Add(miniDiscPattern);
                    rebuilt.Add(parts[i]);
                    rebuilt.Add(AppendFilterPattern(parts[i + 1], "*.aea"));
                }
                else
                {
                    rebuilt.Add(parts[i]);
                    rebuilt.Add(parts[i + 1]);
                }
            }

            return string.Join("|", rebuilt);
        }

        private static string AppendFilterPattern(string pattern, string extensionPattern)
        {
            if (pattern.Contains(extensionPattern, StringComparison.OrdinalIgnoreCase))
                return pattern;

            string suffix = pattern.EndsWith(';') ? string.Empty : ";";
            return pattern + suffix + extensionPattern;
        }

        private static int GetLastFilterIndex(string filter)
        {
            return Math.Max(1, filter.Split('|').Length / 2);
        }

        private static string AddNus3BankSaveFilter(string filter, bool includeNub2 = false)
        {
            bool hasNus3Bank = filter.Contains("*.nus3bank", StringComparison.OrdinalIgnoreCase);
            bool hasNub2 = filter.Contains("*.nub2", StringComparison.OrdinalIgnoreCase);

            if (hasNus3Bank && (!includeNub2 || hasNub2))
                return filter;

            if (!hasNus3Bank)
                filter += "|NUS3BANK Sound Bank (*.nus3bank)|*.nus3bank;";

            if (includeNub2 && !hasNub2)
                filter += "|NUB2 Sound Bank (*.nub2)|*.nub2;";

            return filter;
        }
        private static string EnsureAtracSaveExtension(string fileName, int filterIndex, string atracExtension)
        {
            if (!string.IsNullOrWhiteSpace(Path.GetExtension(fileName)))
                return fileName;

            return filterIndex switch
            {
                2 => fileName + ".nus3bank",
                3 => fileName + ".nub2",
                _ => fileName + atracExtension,
            };
        }
        // Failed decodes may be absent from the preview, so match by original temporary path first.
        private static Dictionary<string, InputJob> IndexAtracEncodeSourceJobs()
        {
            string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");
            var jobs = new Dictionary<string, InputJob>(Generic.InputJobs.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Generic.InputJobs.Count; i++)
            {
                var job = Generic.InputJobs[i];
                jobs.TryAdd(Utils.MakeTempUniquePath(tempDir, job.OriginPath, i, ".ata"), job);
            }
            return jobs;
        }

        private bool ShowNus3BankMultiEncodeSettings()
        {
            if (Generic.OpenFilePaths is null || Generic.OpenFilePaths.Length <= 1)
                return false;

            if (Generic.InputJobs.Count != Generic.OpenFilePaths.Length)
            {
                string[] origins = Generic.OriginOpenFilePaths is not null && Generic.OriginOpenFilePaths.Length == Generic.OpenFilePaths.Length
                    ? Generic.OriginOpenFilePaths
                    : Generic.OpenFilePaths;
                Generic.BuildInputJobsFromPaths(Generic.OpenFilePaths, origins);
            }

            using var form = new FormNus3BankMultiEncode(
                BuildNus3BankMultiEncodeStreamSettings(),
                Generic.Nus3BankEncodeCodecFlag,
                Generic.Nus3BankEncodeSamplingRate);
            DialogResult dialogResult = form.ShowDialog(this);
            IReadOnlyList<Nus3BankEncodeStreamSetting> currentSettings = dialogResult == DialogResult.OK
                ? form.StreamSettings
                : form.GetCurrentStreamSettings();
            ApplyNus3BankMultiEncodeLoopSettings(currentSettings);

            if (dialogResult != DialogResult.OK)
                return false;

            Generic.Nus3BankEncodeCodecFlag = form.SelectedAtracFlag;
            Generic.Nus3BankEncodeSamplingRate = form.SelectedSamplingRate;
            Generic.Nus3BankEncodeStreamSettings = form.StreamSettings.ToList();
            Generic.ATRACFlag = form.SelectedAtracFlag;
            return true;
        }

        private void ApplyNus3BankMultiEncodeLoopSettings(IReadOnlyList<Nus3BankEncodeStreamSetting> settings)
        {
            foreach (Nus3BankEncodeStreamSetting setting in settings)
                LoopPointController.UpdateLoopPointsBySourceIndex(setting.SourceIndex, setting.LoopStart, setting.LoopEnd);

            if (FLPC is not null && !FLPC.IsDisposed)
            {
                FLPC.RefreshLoopStateFromGeneric();
                return;
            }

            if (settings.Count == 0)
                return;

            Nus3BankEncodeStreamSetting first = settings[0];
            textBox_LoopStart.Text = first.LoopStart?.ToString() ?? string.Empty;
            textBox_LoopEnd.Text = first.LoopEnd?.ToString() ?? string.Empty;
        }

        private static List<Nus3BankEncodeStreamSetting> BuildNus3BankMultiEncodeStreamSettings()
        {
            var settings = new List<Nus3BankEncodeStreamSetting>();
            for (int i = 0; i < Generic.InputJobs.Count; i++)
            {
                InputJob job = Generic.InputJobs[i];
                string sourcePath = string.IsNullOrWhiteSpace(job.OriginPath) ? job.WorkPath : job.OriginPath;
                string streamName = Path.GetFileNameWithoutExtension(sourcePath);
                if (string.IsNullOrWhiteSpace(streamName))
                    streamName = Path.GetFileNameWithoutExtension(job.DisplayName);
                if (string.IsNullOrWhiteSpace(streamName))
                    streamName = $"stream_{i:D4}";

                (int? loopStart, int? loopEnd) = GetNus3BankMultiEncodeLoopInfo(i);
                settings.Add(new Nus3BankEncodeStreamSetting
                {
                    SourceIndex = i,
                    StreamName = streamName,
                    LoopStart = loopStart,
                    LoopEnd = loopEnd,
                });
            }

            return settings;
        }

        private static (int? Start, int? End) GetNus3BankMultiEncodeLoopInfo(int index)
        {
            if (Generic.MultipleFilesLoopOKFlags is not null &&
                index < Generic.MultipleFilesLoopOKFlags.Length &&
                Generic.MultipleFilesLoopOKFlags[index] &&
                index < Generic.MultipleLoopStarts.Length &&
                index < Generic.MultipleLoopEnds.Length &&
                Generic.MultipleLoopEnds[index] > Generic.MultipleLoopStarts[index])
            {
                return (Generic.MultipleLoopStarts[index], Generic.MultipleLoopEnds[index]);
            }

            // The metadata buffer may retain the decoded source range after the
            // loop has been disabled. Only the explicit per-stream flag decides
            // whether NUSound Multi Encode should emit a loop.
            return (null, null);
        }

        private bool PrepareNus3BankMultiEncodeSavePath(bool manual)
        {
            string defaultName = BuildNus3BankMultiEncodeDefaultName();
            if (manual)
            {
                string folder = Config.Entry["Save_Isfolder"].Value;
                if (string.IsNullOrWhiteSpace(folder))
                    return false;

                if (bool.Parse(Config.Entry["Save_IsSubfolder"].Value))
                {
                    string suffix = Config.Entry["Save_Subfolder_Suffix"].Value;
                    if (!string.IsNullOrWhiteSpace(suffix))
                        folder = Path.Combine(folder, suffix);
                }

                Directory.CreateDirectory(folder);
                string savePath = Path.Combine(folder, defaultName + ".nus3bank");
                Generic.SavePath = savePath;
                Generic.ProgressMax = Generic.OpenFilePaths.Length;
                return true;
            }

            bool includeNub2 = Generic.Nus3BankEncodeCodecFlag == 0 || Generic.ATRACFlag == 0;
            string filter = includeNub2
                ? "NUS3BANK Sound Bank (*.nus3bank)|*.nus3bank;|NUB2 Sound Bank (*.nub2)|*.nub2;"
                : "NUS3BANK Sound Bank (*.nus3bank)|*.nus3bank;";

            SaveFileDialog sfd = new()
            {
                FileName = defaultName,
                InitialDirectory = "",
                Filter = filter,
                DefaultExt = "nus3bank",
                AddExtension = true,
                FilterIndex = 1,
                Title = Localization.SaveDialogTitle,
                OverwritePrompt = true,
                RestoreDirectory = true
            };

            using (sfd)
            {
                if (sfd.ShowDialog(this) != DialogResult.OK)
                    return false;

                Generic.SavePath = EnsureNus3BankSaveExtension(sfd.FileName, sfd.FilterIndex, includeNub2);
                if (includeNub2 && Nus3BankFile.HasNub2Extension(Generic.SavePath))
                {
                    Generic.Nus3BankEncodeCodecFlag = 0;
                    Generic.ATRACFlag = 0;
                }
                Generic.ProgressMax = Generic.OpenFilePaths.Length;
                return true;
            }
        }

        private static string BuildNus3BankMultiEncodeDefaultName()
        {
            string name = string.Empty;

            if (Generic.IsLoadFolder && !string.IsNullOrWhiteSpace(Generic.LoadFolderRootPath))
                name = Path.GetFileName(Generic.LoadFolderRootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            if (string.IsNullOrWhiteSpace(name) && Generic.InputJobs.Count > 0)
                name = Path.GetFileNameWithoutExtension(Generic.InputJobs[0].OriginPath) + "_multi";

            if (string.IsNullOrWhiteSpace(name))
                name = "NUS3BANK";

            char[] invalid = Path.GetInvalidFileNameChars();
            string sanitized = new(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            return string.IsNullOrWhiteSpace(sanitized) ? "NUS3BANK" : sanitized.Trim();
        }

        private static string EnsureNus3BankSaveExtension(string fileName, int filterIndex = 1, bool includeNub2 = true)
        {
            if (Nus3BankFile.HasNub2Extension(fileName))
                return includeNub2 ? fileName : Path.ChangeExtension(fileName, ".nus3bank");

            if (string.Equals(Path.GetExtension(fileName), ".nus3bank", StringComparison.OrdinalIgnoreCase))
                return fileName;

            return Path.ChangeExtension(fileName, includeNub2 && filterIndex == 2 ? ".nub2" : ".nus3bank");
        }
        private void PrepareNus3BankFormat(string path)
        {
            Config.Load(xmlpath);

            Generic.IsWave = false;
            Generic.IsATRAC = false;
            Generic.IsNus3Bank = true;
            Generic.IsATW = false;
            Generic.IsPlaybackNus3Bank = false;
            Generic.IsATRACLooped = false;
            Generic.Nus3BankDecodeToFolder = false;
            Generic.Nus3BankExtractEmbedded = false;
            Generic.Nus3BankPlaybackTempPaths.Clear();
            Generic.Nus3BankPlaybackOriginPaths = null!;
            SetNus3BankEncodeOutput(false);

            panel_Main.BackgroundImage = Resources.SIE;
            label_Formattxt.Text = Nus3BankFile.HasNub2Extension(path) ? "NUB2" : "NUS3BANK";
            toolStripDropDownButton_EF.Enabled = false;
            toolStripDropDownButton_EF.Visible = false;
            toolStripStatusLabel_EncMethod.Enabled = false;
            toolStripStatusLabel_EncMethod.Visible = false;
            button_Decode.Enabled = true;
            button_Encode.Enabled = false;
            groupBox_Loop.Enabled = false;
            textBox_LoopStart.Text = string.Empty;
            textBox_LoopEnd.Text = string.Empty;
            int outputCount = ApplyNus3BankLoopStateToUi(path);
            UpdateConversionButtonText();

            if (!Utils.GetBool("PlaybackNus3Bank", true))
                return;

            if (PlaybackNus3BankConvert(outputCount))
            {
                Generic.IsPlaybackNus3Bank = true;
                ActivateOrDeactivateLPC(true);
                CheckLPCException();
            }
            else
            {
                Generic.IsPlaybackNus3Bank = false;
                Generic.Nus3BankDecodeToFolder = false;
                Generic.Nus3BankPlaybackTempPaths.Clear();
                Generic.Nus3BankPlaybackOriginPaths = null!;
            }
        }

        private bool PlaybackNus3BankConvert(int outputCount)
        {
            string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");

            Common.Utils.DeleteDirectoryFiles(tempDir);
            Generic.Nus3BankPlaybackTempPaths.Clear();
            Generic.Nus3BankPlaybackOriginPaths = null!;
            Generic.Nus3BankOutputCount = 0;
            Generic.Nus3BankExtractEmbedded = false;

            if (outputCount <= 0)
            {
                DebugWarn("NUS3/NUB2 playback preview skipped: no decodable RIFF/WAVE PCM, ATRAC3, ATRAC9, or IVAG subfiles were found.");
                return false;
            }

            Generic.Nus3BankDecodeToFolder = true;
            Generic.IsPlaybackNus3Bank = true;
            Generic.ProgressMax = outputCount;
            Generic.ProcessFlag = Constants.ProcessType.Decode;

            try
            {
                using FormProgress formProgress = new FormProgress();
                formProgress.ShowDialog(this);
            }
            finally
            {
                Generic.Nus3BankDecodeToFolder = false;
            }

            if (Generic.Result == false || Generic.cts.IsCancellationRequested)
            {
                bool cancelled = Generic.cts.IsCancellationRequested;
                Generic.cts.Dispose();
                Generic.IsPlaybackNus3Bank = false;
                Common.Utils.DeleteDirectoryFiles(tempDir);

                if (cancelled)
                {
                    DebugWarn("NUS3/NUB2 playback preview cancelled.");
                    MessageBox.Show(this, Localization.CancelledCaption, Localization.MSGBoxAbortedCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    ResetStatus();
                }
                else
                {
                    DebugWarn("NUS3/NUB2 playback preview decode failed.");
                }

                return false;
            }

            Generic.cts.Dispose();

            string[] previewPaths = Generic.Nus3BankPlaybackTempPaths
                .Where(File.Exists)
                .ToArray();

            if (previewPaths.Length == 0)
            {
                Generic.IsPlaybackNus3Bank = false;
                Common.Utils.DeleteDirectoryFiles(tempDir);
                DebugWarn("NUS3BANK playback preview produced no temporary WAV files.");
                return false;
            }

            Generic.pATRACOpenFilePaths = previewPaths;
            Generic.Nus3BankPlaybackOriginPaths = previewPaths;
            Generic.ProgressMax = previewPaths.Length;
            return true;
        }

        private bool PrepareNus3BankDecodeFolder(bool manual, int outputCount)
        {
            string folderPath;
            if (manual)
            {
                string suffix = string.Empty;
                if (bool.Parse(Config.Entry["Save_IsSubfolder"].Value))
                    suffix = Config.Entry["Save_Subfolder_Suffix"].Value ?? string.Empty;

                folderPath = string.IsNullOrWhiteSpace(suffix)
                    ? Config.Entry["Save_Isfolder"].Value
                    : Path.Combine(Config.Entry["Save_Isfolder"].Value, suffix);
            }
            else
            {
                using FolderBrowserDialog fbd = new()
                {
                    Description = Localization.FolderSaveDialogTitle,
                    RootFolder = Environment.SpecialFolder.MyDocuments,
                    SelectedPath = @"",
                };

                if (fbd.ShowDialog() != DialogResult.OK)
                    return false;

                folderPath = fbd.SelectedPath;
            }

            Directory.CreateDirectory(folderPath);

            Generic.FolderSavePath = folderPath;
            Generic.ProgressMax = Math.Max(outputCount, 1);
            Generic.Nus3BankDecodeToFolder = true;
            return true;
        }

        private static int MoveTempNus3BankOutputsToFolder(string folderPath)
        {
            string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");
            if (!Directory.Exists(tempDir))
                return 0;

            Directory.CreateDirectory(folderPath);
            int moved = 0;
            string searchPattern = Generic.Nus3BankExtractEmbedded ? "*" : "*.wav";
            foreach (string tempFile in Directory.GetFiles(tempDir, searchPattern, SearchOption.TopDirectoryOnly))
            {
                if (Generic.Nus3BankExtractEmbedded && string.Equals(Path.GetExtension(tempFile), ".tmp", StringComparison.OrdinalIgnoreCase))
                    continue;

                string dest = Common.Utils.MakeNonCollidingPath(Path.Combine(folderPath, Path.GetFileName(tempFile)));
                File.Move(tempFile, dest);
                if (File.Exists(dest) && new FileInfo(dest).Length > 0)
                    moved++;
            }

            return moved;
        }

        private void CloseLpcPanelForCleanup()
        {
            try
            {
                if (FLPC is not null && !FLPC.IsDisposed)
                {
                    if (FLPC.Visible)
                    {
                        FLPC.Close();
                    }

                    FLPC.Dispose();
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            finally
            {
                FLPC = null;
            }
        }

        private void ResetStatus()
        {
            toolStripStatusLabel_Status.ToolTipText = string.Empty;
            AllowDrop = true;
            CloseLpcPanelForCleanup();
            // Cancelled imports reach this reset directly, before any file is loaded.
            ClearTemporaryJacketFiles();
            Utils.ATWCheck(Generic.IsATW);
            Generic.IsWave = false;
            Generic.IsATRAC = false;
            Generic.IsNus3Bank = false;
            Generic.IsPlaybackNus3Bank = false;
            Generic.IsMiniDiscAtrac1Input = false;
            Generic.IsWalkmanOmaInput = false;
            Generic.IsPlaybackConversion = false;
            Generic.Nus3BankDecodeToFolder = false;
            Generic.Nus3BankExtractEmbedded = false;
            SetNus3BankEncodeOutput(false);
            Generic.Nus3BankEncodeCodecFlag = 0;
            Generic.Nus3BankEncodeStreamSettings.Clear();
            Generic.Nus3BankPlaybackTempPaths.Clear();
            Generic.Nus3BankPlaybackOriginPaths = null!;
            Generic.Nus3BankOutputCount = 0;
            Generic.IsATRACLooped = false;
            Generic.ReadedATRACFlag = -1;

            Generic.OpenFilePaths = null!;
            Generic.pATRACOpenFilePaths = null!;
            Generic.OriginOpenFilePaths = null!;
            Generic.InputJobs.Clear();
            Generic.LoadFolderRootPath = null;
            Generic.FolderOpenPaths = null!;
            Generic.SubFolderOpenPaths = null!;
            Generic.IsLoadFolder = false;

            Generic.SavePath = null!;
            Generic.FolderSavePath = null!;
            Generic.pATRACSavePath = null!;
            Generic.pATRACFolderSavePath = null!;

            Generic.ProcessFlag = Constants.ProcessType.None;
            Generic.ProgressMax = -1;
            /*if (panel_Main.BackgroundImage is not null)
            {
                panel_Main.BackgroundImage.Dispose();
            }
            panel_Main.BackgroundImage = null!;*/
            button_Decode.Enabled = false;
            button_Encode.Enabled = false;
            toolStripStatusLabel_Status.Text = Localization.NotReadyCaption;
            toolStripStatusLabel_Status.ForeColor = Color.Red;
            label_NotReaded.Text = Localization.OpenFileCaption;
            label_NotReaded.Visible = true;
            label_File.Visible = false;
            label_Format.Visible = false;
            label_Size.Visible = false;
            label_Filepath.Visible = false;
            label_Sizetxt.Visible = false;
            label_Formattxt.Visible = false;
            toolStripDropDownButton_EF.Enabled = false;
            toolStripDropDownButton_EF.Visible = false;
            if (nus3bankToolStripMenuItem is not null)
            {
                nus3bankToolStripMenuItem.Visible = false;
                nus3bankToolStripMenuItem.Enabled = false;
            }
            toolStripStatusLabel_EncMethod.Enabled = false;
            toolStripStatusLabel_EncMethod.Visible = false;
            closeFileCToolStripMenuItem.Enabled = false;
            groupBox_Loop.Enabled = false;
            textBox_LoopStart.Text = string.Empty;
            textBox_LoopEnd.Text = string.Empty;

            Generic.MultipleFilesLoopOKFlags = [];
            Generic.MultipleLoopStarts = [];
            Generic.MultipleLoopEnds = [];
            Generic.ATRACMetadataBuffers = [];
            Generic.ATRACMultiMetadataBuffer = null!;

            if (bool.Parse(Config.Entry["ATRACEncodeSource"].Value))
            {
                Utils.DeleteDirectory(Generic.ATRACEncodeSourceTempPath);
                Generic.ATRACEncodeSourceTempPath = null!;
            }
            UpdateConversionButtonText();
        }

        /// <summary>
        /// ファイルを選択
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OpenExplicitPlaylist()
        {
            using var picker = new OpenFileDialog { Filter = PlaylistAudio.Filter, Multiselect = true, RestoreDirectory = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            OpenInputSelection(picker.FileNames, explicitPlaylist: true);
        }
        private void LoadExplicitPlaylist()
        {
            using var picker = new OpenFileDialog { Filter = "ATRACTool playlist|*.atplaylist", RestoreDirectory = true };
            if (picker.ShowDialog(this) == DialogResult.OK)
                ShowExplicitPlaylist(new WindowPortablePlaylist(playlistFile: picker.FileName, autoPlay: true));
        }
        private void ShowExplicitPlaylist(WindowPortablePlaylist player)
        {
            using (player)
            {
                ResetToInitialState();
                try { player.ShowDialog(this); }
                finally { ResetToInitialState(); }
            }
        }

        private void FilesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string filter = AddDsdOpenFilter(AddMiniDiscOpenFilter(AddNus3BankOpenFilter(Localization.Filters)));
            using var picker = new OpenFileDialog { Filter = filter, FilterIndex = GetLastFilterIndex(filter),
                Title = Localization.OpenDialogTitle, Multiselect = true, RestoreDirectory = true };
            if (picker.ShowDialog(this) == DialogResult.OK) OpenInputSelection(picker.FileNames);
        }

        /// <summary>
        /// フォルダーを選択
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FolderToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using var picker = new FolderBrowserDialog { Description = Localization.FolderLoadDialogTitle,
                RootFolder = Environment.SpecialFolder.MyDocuments, Multiselect = true };
            if (picker.ShowDialog(this) == DialogResult.OK) OpenInputSelection(picker.SelectedPaths);
        }

        /// <summary>
        /// ドラッグアンドドロップ処理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FormMain_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        /// <summary>
        /// ドラッグアンドドロップでファイルを読み込む
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FormMain_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) OpenInputSelection(paths);
        }

        private void FormMain_FormClosing(object sender, FormClosingEventArgs e)
        {
            _isClosing = true;
            DebugInfo($"[FormMain] Closing requested. process={Common.Generic.ProcessFlag}");

            bool isBusy = Common.Generic.ProcessFlag != Constants.ProcessType.None
                  && Common.Generic.cts != null
                  && !Common.Generic.cts.IsCancellationRequested;

            if (isBusy)
            {
                DebugWarn($"[FormMain] Closing delayed: process is busy. process={Common.Generic.ProcessFlag}");
                // ★まず閉じるのを止める（デッドロック/再帰防止）
                e.Cancel = true;

                if (Interlocked.Exchange(ref _closingCancelIssued, 1) == 0)
                {
                    try { Common.Generic.cts!.Cancel(); DebugWarn("[FormMain] Cancellation requested during close."); } catch { }
                }

                // すぐ戻る。停止完了後に自分で Close する
                return;
            }

            // ★Cancel は一度だけ（再入防止）
            if (Interlocked.Exchange(ref _closingCancelIssued, 1) == 0)
            {
                try
                {
                    var cts = Common.Generic.cts;
                    if (cts != null && !cts.IsCancellationRequested)
                    {
                        cts.Cancel();
                    }
                }
                catch
                {
                    // StackOverflow は catch 不可。ここは通常例外だけ握る
                }
            }

            /*bool Debugmode = Utils.GetBool("Debugmode", false);
            if (Debugmode)
            {
                CloseDebug();
            }*/

            try
            {
                // デバッグウインドウが生きているなら閉じる（同期Invokeは避ける）
                var wd = windowDebug;
                if (wd != null)
                {
                    wd.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { wd.Close(); } catch { }
                    }));
                }

                // 以後ログを吐かないようにする
                _debugReady.Reset();
                while (_debugMsgQueue.TryDequeue(out _)) { }
            }
            catch { }


            //base.OnFormClosing(e);
        }

        /// <summary>
        /// フォーム終了後の後処理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FormMain_FormClosed(object sender, FormClosedEventArgs e)
        {
            ActivateOrDeactivateLPC(false);
            Utils.ATWCheck(Generic.IsATW);

            string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");

            try
            {
                if (Directory.Exists(tempDir))
                {
                    Common.Utils.DeleteDirectoryFiles(tempDir);

                    // 念のため、空でなくても再帰削除したい場合は true を付ける
                    Directory.Delete(tempDir, true);
                }
            }
            catch (Exception ex)
            {
                // 終了処理なので、致命的でない限りログだけに留めるのが無難
                Debug.WriteLine("Failed to clean temp dir: " + ex);
                DebugWarn($"[FormMain] Failed to clean temp directory. path={tempDir}, error={ex.Message}");
            }

        }

        private enum AtracLoadMode { DecodeOnly, DecodeImmediately, Preview, EncodeSource }

        private static AtracLoadMode GetAtracLoadMode()
        {
            if (Utils.GetBool("FasterATRAC")) return AtracLoadMode.DecodeImmediately;
            if (Utils.GetBool("PlaybackATRAC", true)) return AtracLoadMode.Preview;
            return Utils.GetBool("ATRACEncodeSource") ? AtracLoadMode.EncodeSource : AtracLoadMode.DecodeOnly;
        }

        private void SetEncodingControls(bool enabled)
        {
            toolStripDropDownButton_EF.Enabled = enabled;
            toolStripDropDownButton_EF.Visible = enabled;
            toolStripStatusLabel_EncMethod.Enabled = enabled;
            toolStripStatusLabel_EncMethod.Visible = enabled;
            button_Decode.Enabled = !enabled;
            button_Encode.Enabled = enabled;
            if (enabled) UpdateNus3BankEncodeMenuAvailability();
        }

        private void ShowEncodingPreview(bool converted)
        {
            if (converted)
            {
                toolStripStatusLabel_Status.ForeColor = Color.Green;
                toolStripStatusLabel_Status.Text = Localization.ReadyCaption;
            }
            ActivateOrDeactivateLPC(true);
            label_Formattxt.Text = converted ? Localization.WAVEConvertedFormatCaption : Localization.WAVEFormatCaption;
            SetEncodingControls(true);
            CheckLPCException();
        }

        private void FormatSorter(bool isEncode, bool convertToWave = false)
        {
            Generic.IsMiniDiscAtrac1Input = false;
            Generic.IsWalkmanOmaInput = false;
            Generic.IsWave = isEncode && !convertToWave;
            Generic.IsATRAC = !isEncode;
            Generic.IsATW = false;

            if (isEncode)
            {
                if (convertToWave)
                {
                    toolStripStatusLabel_Status.ForeColor = Color.Orange;
                    toolStripStatusLabel_Status.Text = Localization.InitializationCaption;
                    label_Formattxt.Text = Localization.InitializationCaption;
                    if (!AudioToWaveConvert()) return;
                }
                ShowEncodingPreview(convertToWave);
            }
            else
            {
                Config.Load(xmlpath);
                var mode = GetAtracLoadMode();
                if (mode == AtracLoadMode.EncodeSource)
                {
                    toolStripStatusLabel_Status.Text = Localization.InitializationCaption;
                    label_Formattxt.Text = Localization.InitializationCaption;
                }
                else
                {
                    panel_Main.BackgroundImage = Resources.SIE;
                    SetEncodingControls(false);
                }

                if (mode == AtracLoadMode.DecodeImmediately)
                {
                    button_Decode.PerformClick();
                }
                else if (mode is AtracLoadMode.Preview or AtracLoadMode.EncodeSource)
                {
                    if (!PlaybackATRACConvert())
                    {
                        ResetStatus();
                        return;
                    }
                    if (mode == AtracLoadMode.EncodeSource)
                        ShowEncodingPreview(converted: true);
                    else
                    {
                        Generic.IsPlaybackATRAC = true;
                        ActivateOrDeactivateLPC(true);
                        CheckLPCException();
                    }
                }
                ApplyUnsupportedEncodeLoopRestrictions();
            }
            UpdateConversionButtonText();
        }

        private bool PlaybackATRACConvert()
        {
            string tempDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp");

            if (Common.Generic.OpenFilePaths.Length == 1) // 単一ファイル
            {
                string originKey =
                    (Common.Generic.InputJobs != null && Common.Generic.InputJobs.Count == 1)
                        ? Common.Generic.InputJobs[0].OriginPath
                        : Common.Generic.OpenFilePaths[0];

                string previewExtension = ".ata";
                Common.Generic.pATRACSavePath = Common.Utils.MakeTempUniquePath(tempDir, originKey, 0, previewExtension);

                Generic.pATRACOpenFilePaths = new[] { Common.Generic.pATRACSavePath };
                Common.Generic.ProgressMax = 1;
            }
            else // 複数ファイル
            {
                Common.Generic.pATRACFolderSavePath = tempDir;
                Common.Generic.ProgressMax = Common.Generic.OpenFilePaths.Length;
            }

            Common.Generic.ProcessFlag = Constants.ProcessType.Decode;

            Generic.IsPlaybackConversion = true;
            try
            {
                FormProgress formProgress = new FormProgress();
                formProgress.ShowDialog(this);
                formProgress.Dispose();
            }
            finally
            {
                Generic.IsPlaybackConversion = false;
            }

            if (Common.Generic.Result == false || Generic.cts.IsCancellationRequested)
            {
                ShowConversionFailure(encoding: false);
                Common.Utils.DeleteDirectoryFiles(tempDir);
                return false;
            }
            else
            {
                if (Common.Generic.OpenFilePaths.Length == 1) // 単一
                {
                    FileInfo fi = new(Common.Generic.pATRACSavePath);
                    Common.Generic.cts.Dispose();
                    if (File.Exists(Common.Generic.pATRACSavePath))
                    {
                        if (fi.Length != 0) // OK
                        {
                            return true;
                        }
                        else // Error
                        {
                            File.Delete(Common.Generic.pATRACSavePath);
                            Common.Utils.DeleteDirectoryFiles(tempDir);
                            MessageBox.Show(this, string.Format("{0}\n\nLog: {1}", Localization.DecodeErrorCaption, Common.Utils.LogSplit(Common.Generic.Log)), Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return false;
                        }
                    }
                    else // Exception
                    {
                        Common.Utils.DeleteDirectoryFiles(tempDir);
                        MessageBox.Show(this, Localization.DecodeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return false;
                    }
                }
                else // 複数
                {
                    Common.Generic.cts.Dispose();

                    // 1) Existing ATRAC previews retain the legacy .ata name.
                    // OMA previews stay as WAV because TraConv produces PCM WAV.
                    for (int i = 0; i < Common.Generic.OpenFilePaths.Length; i++)
                    {
                        string originKey =
                            (Common.Generic.InputJobs != null && Common.Generic.InputJobs.Count == Common.Generic.OpenFilePaths.Length)
                                ? Common.Generic.InputJobs[i].OriginPath
                                : Common.Generic.OpenFilePaths[i];

                        string tempWav = Common.Utils.MakeTempUniquePath(tempDir, originKey, i, ".wav");
                        if (Generic.IsWalkmanOmaInput)
                            continue;

                        string tempAta = Common.Utils.MakeTempUniquePath(tempDir, originKey, i, ".ata");

                        if (!File.Exists(tempWav))
                        {
                            // 変換失敗 or 既に消えた
                            continue;
                        }

                        // 既存があれば上書き回避（念のため）
                        if (File.Exists(tempAta)) File.Delete(tempAta);

                        File.Move(tempWav, tempAta);
                    }

                    // 2) Resolve the actual preview files.
                    var ok = new List<string>();
                    for (int i = 0; i < Common.Generic.OpenFilePaths.Length; i++)
                    {
                        string originKey =
                            (Common.Generic.InputJobs != null && Common.Generic.InputJobs.Count == Common.Generic.OpenFilePaths.Length)
                                ? Common.Generic.InputJobs[i].OriginPath
                                : Common.Generic.OpenFilePaths[i];

                        string previewExtension = Generic.IsWalkmanOmaInput ? ".wav" : ".ata";
                        string tempAta = Common.Utils.MakeTempUniquePath(tempDir, originKey, i, previewExtension);

                        if (!File.Exists(tempAta))
                            continue;

                        try
                        {
                            var fi = new FileInfo(tempAta);
                            if (fi.Length > 0)
                            {
                                ok.Add(tempAta);
                            }
                            else
                            {
                                File.Delete(tempAta);
                            }
                        }
                        catch
                        {
                            // 競合（削除済み等）はスキップ
                        }
                    }

                    if (ok.Count == 0)
                    {
                        Common.Utils.DeleteDirectoryFiles(tempDir);
                        MessageBox.Show(this, string.Format("{0}\n\nLog: {1}", Localization.DecodeErrorCaption, Common.Utils.LogSplit(Common.Generic.Log)),
                            Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return false;
                    }

                    // 3) pATRACOpenFilePaths を確定（ここで旧方式で作り直さない）
                    Generic.pATRACOpenFilePaths = ok.ToArray();

                    // 表示は “元のファイル名” を使う（tempの一意名は表示しない）
                    label_Filepath.Text = Common.Generic.OpenFilePaths[0];

                    if (ok.Count == Common.Generic.OpenFilePaths.Length)
                    {
                        return true; // 全成功
                    }
                    else
                    {
                        MessageBox.Show(this, Localization.DecodePartialCaption, Localization.MSGBoxWarningCaption,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return true; // 一部成功でも進める設計なら true
                    }
                }
            }
        }

        /// <summary>
        /// LPCの処理
        /// </summary>
        /// <param name="flag">フラグ (true or false)</param>
        private bool TryShowLpcPanel()
        {
            CloseLpcPanelForCleanup();

            var lpc = new FormLPC(false)
            {
                TopLevel = false
            };
            FLPC = lpc;
            panel_Main.Controls.Add(lpc);

            try
            {
                lpc.Show();
            }
            catch (Exception ex)
            {
                DebugError($"[FormMain] Failed to show FormLPC. error={ex}");
                Generic.LPCException = true;
                CloseLpcPanelForCleanup();
                return false;
            }

            if (lpc.IsDisposed || !lpc.PlaybackInitialized)
            {
                DebugWarn("[FormMain] FormLPC playback initialization did not complete. Closing the LPC panel safely.");
                Generic.LPCException = true;
                CloseLpcPanelForCleanup();
                return false;
            }

            Generic.LPCException = false;
            return true;
        }

        private void ActivateOrDeactivateLPC(bool flag)
        {
            if (Generic.OpenFilePaths == null) return;
            if (!flag)
            {
                CloseLpcPanelForCleanup();
                return;
            }
            if (Generic.IsMiniDiscAtrac1Input || Generic.IsWalkmanOmaInput) return;
            bool playbackEnabled = Utils.GetBool("PlaybackATRAC");
            if (!TryShowLpcPanel() || FLPC is not { IsDisposed: false } preview) return;

            if (playbackEnabled && Generic.IsPlaybackATRAC)
            {
                Generic.IsPlaybackATRAC = false;
                return;
            }
            if (Generic.IsWalkman)
            {
                preview.LoopCheckEnable = false;
                return;
            }

            ApplyPreviewCaution(preview, refreshing: false);
            if (Generic.IsAT3LoopPoint || Generic.IsAT3LoopSound || Generic.IsAT9LoopPoint || Generic.IsAT9LoopSound)
                MessageBox.Show(this, Localization.PreviewWarningCaption, Localization.MSGBoxWarningCaption,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void CheckLPCException()
        {
            if (Generic.LPCException)
            {
                Generic.LPCException = false;
                ResetStatus();
                return;
            }
        }

        public static void SetMetaDatas()
        {
            if (!Generic.IsATRAC || Generic.OpenFilePaths is not { Length: > 0 } paths ||
                FormLPC.FormLPCInstance is not { IsDisposed: false } lpc) return;

            int[] loop = new int[2];
            uint position = lpc.ButtonPosition;
            Generic.IsATRACLooped = paths.Length == 1
                ? Utils.GetATRACLooped(Generic.ATRACMetadataBuffers, loop)
                : position > 0 && Utils.GetATRACLoopedMulti(Generic.pATRACOpenFilePaths,
                    Generic.ATRACMultiMetadataBuffer, loop, position - 1);
            if (!Generic.IsATRACLooped) return;

            lpc.checkBox_LoopEnable.Checked = true;
            lpc.BufferLoopPosition = loop;
        }

        private void label_NotReaded_Click(object sender, EventArgs e)
        {

        }

        private void EncodeMethodIsATRAC(bool flag)
        {
            switch (flag)
            {
                case true:
                    FLPC?.SetLoopEditingAvailable(true);
                    Common.Generic.IsWalkman = false;
                    break;
                case false:
                    FLPC?.SetLoopEditingAvailable(false);
                    Common.Generic.IsWalkman = true;
                    break;
            }
            if (Generic.IsMiniDisc || Generic.IsWalkman)
                ApplyUnsupportedEncodeLoopRestrictions();
            else
                FLPC?.RefreshLoopStateFromGeneric();
            UpdateConversionButtonText();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="deencflag">フラグ (true:Encode, false:Decode)</param>
        /// <param name="swit">switch式</param>
        private static void SetWalkmanMultiConvertFormats(bool deencflag, int swit)
        {
            if (!deencflag)
            {
                switch (swit)
                {
                    case 0:
                        break;
                    case 1:
                        break;
                    case 2:
                        break;
                    default:
                        break;
                }
            }
            else
            {
                Generic.WalkmanMultiConvExt = Utils.GetWalkmanExtension(swit);
            }
        }

        private bool PrepareWalkmanEncodeOutputFormat(bool selectEachTime)
        {
            if (selectEachTime)
            {
                using FormSelectWalkmanFormats formatDialog = new(true);
                if (formatDialog.ShowDialog(this) != DialogResult.OK)
                    return false;
            }

            int outputFormat = Utils.NormalizeWalkmanOutputFormatIndex(
                Utils.GetInt("Walkman_EveryFmt_OutputFmt", 1));

            if (Utils.IsWalkmanDrmProtectedOutputFormat(outputFormat))
            {
                string warningMessage = Localization.ResourceManager.GetString("WalkmanDrmFormatWarningCaption")
                    ?? "You are about to convert to a DRM-protected format. Conversion can continue, but the result might not be playable on the target device. Do you want to continue?";
                DialogResult warningResult = MessageBox.Show(
                    this,
                    warningMessage,
                    Localization.MSGBoxWarningCaption,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (warningResult != DialogResult.Yes)
                    return false;
            }

            SetWalkmanMultiConvertFormats(true, outputFormat);
            Config.Entry["Walkman_FileType"].Value = Utils.GetWalkmanFileType(outputFormat);
            Generic.WalkmanEveryFilter = Utils.GetWalkmanSaveFilter(outputFormat);
            return true;
        }

        private void TextBox_LoopStart_KeyPress(object sender, KeyPressEventArgs e)
        {
            //0～9と、バックスペース以外の時は、イベントをキャンセルする
            if ((e.KeyChar < '0' || '9' < e.KeyChar) && e.KeyChar != '\b')
            {
                e.Handled = true;
            }

        }

        private void TextBox_LoopEnd_KeyPress(object sender, KeyPressEventArgs e)
        {
            //0～9と、バックスペース以外の時は、イベントをキャンセルする
            if ((e.KeyChar < '0' || '9' < e.KeyChar) && e.KeyChar != '\b')
            {
                e.Handled = true;
            }

        }

        private void TextBox_LoopStart_TextChanged(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(textBox_LoopStart.Text))
            {
                return;
            }

            if (!int.TryParse(textBox_LoopStart.Text, out int loopStart))
            {
                return;
            }

            FormLPC? lpc = FormLPC.FormLPCInstance;
            if (lpc is null || lpc.IsDisposed)
            {
                return;
            }

            if (!Generic.IsLPCStreamingReloaded)
            {
                if (lpc.TotalSamples < loopStart)
                {
                    textBox_LoopStart.Text = textBox_LoopStart.Text.Remove(textBox_LoopStart.TextLength - 1);
                    return;
                }
            }

            lpc.SetLoopStartSamples(loopStart);
        }

        private void TextBox_LoopEnd_TextChanged(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(textBox_LoopEnd.Text))
            {
                return;
            }

            if (!int.TryParse(textBox_LoopEnd.Text, out int loopEnd))
            {
                return;
            }

            FormLPC? lpc = FormLPC.FormLPCInstance;
            if (lpc is null || lpc.IsDisposed)
            {
                return;
            }

            if (!Generic.IsLPCStreamingReloaded)
            {
                if (lpc.TotalSamples < loopEnd)
                {
                    textBox_LoopEnd.Text = textBox_LoopEnd.Text.Remove(textBox_LoopEnd.TextLength - 1);
                    return;
                }
            }

            lpc.SetLoopEndSamples(loopEnd);
        }

        private void groupBox_Loop_Enter(object sender, EventArgs e)
        {

        }
    }
}
