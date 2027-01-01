using ATRACTool_Reloaded.Localizable;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using static ATRACTool_Reloaded.Common.Constants;

namespace ATRACTool_Reloaded
{
    public class Common
    {
        public static readonly string xmlpath = Directory.GetCurrentDirectory() + @"\app.config";

        internal static class AssemblyState
        {
            public const bool IsDebug =
        #if DEBUG
            true;
        #else
            false;
        #endif
        }

        public static class Constants
        {
            public enum ProcessType
            {
                None = -1,
                Decode = 0,
                Encode = 1,
                AudioToWave = 2,
                WaveToAudio = 3,
                Update = 4,
            }

            public enum WTAType
            {
                Hz8000 = 0,
                Hz12000 = 1,
                Hz16000 = 2,
                Hz24000 = 3,
                Hz32000 = 4,
                Hz44100 = 5,
                Hz48000 = 6,
            }

            public enum WalkmanFormatType
            {
                ATRAC3_OMA = 0,
                ATRAC3_OMG = 1,
                ATRAC3_AL = 2,
                ATRAC3_KDR = 3,
                ATRAC3plus_OMA = 4,
                ATRAC3plus_OMG = 5,
                ATRAC3plus_AL = 6,
                ATRAC3plus_KDR = 7,
            }

            public enum ATRAC3ConsoleType
            {
                PSP = 0,
                PS3 = 1
            }

            public enum ATRAC9ConsoleType
            {
                PSV = 0,
                PS4 = 1
            }

            /// <summary>
            /// MiniDisc recording modes. SP uses ATRAC1; LP2 and LP4 use the
            /// 44.1 kHz ATRAC3 profiles defined by the MDLP specification.
            /// </summary>
            public enum MiniDiscMode
            {
                SP = 0,
                LP2 = 1,
                LP4 = 2
            }

            public enum LPCPlaybackMethodType
            {
                DirectSound = 0,
                WasapiShared = 1,
                WasapiExclusive = 2,
                ASIO = 3
            }
        }

        public sealed class WalkmanMeta
        {
            public string Title { get; set; } = "";
            public string SortTitle { get; set; } = "";
            public string Subtitle { get; set; } = "";
            public string SortSubtitle { get; set; } = "";
            public string Artist { get; set; } = "";
            public string SortArtist { get; set; } = "";
            public string ArtistUrl { get; set; } = "";
            public string Album { get; set; } = "";
            public string SortAlbum { get; set; } = "";
            public string AlbumArtist { get; set; } = "";
            public string SortAlbumArtist { get; set; } = "";
            public string Genre { get; set; } = "";
            public string Composer { get; set; } = "";
            public string Lyricist { get; set; } = "";
            public string TrackNumber { get; set; } = "";
            public string TotalTracks { get; set; } = "";
            public string ReleaseYear { get; set; } = "";
            public string Import { get; set; } = "";
            public string Duration { get; set; } = "";
            public string MilliSecond { get; set; } = "";

            // ★必須：--FileType（未指定だとPCM16になりタグが付かない）
            public string FileType { get; set; } = "";   // 例: "OMA3" / "OMAP" 等

            // ★Jacket
            public string JacketPath { get; set; } = ""; // 画像ファイルパス
            public string JacketMode { get; set; } = "Auto"; // Auto/Picture/Text/Delete (traconv仕様に合わせる)

            public string LyricsMode { get; set; } = "";
            public string LyricsPath { get; set; } = "";

            public string LinerNotesMode { get; set; } = "";
            public string LinerNotesPath { get; set; } = "";

            public WalkmanMeta Clone()
            {
                return (WalkmanMeta)MemberwiseClone();
            }

            public void ClearTagFieldsKeepRequired()
            {
                // タグ類だけ消す
                Title = "";
                SortTitle = "";
                Subtitle = "";
                SortSubtitle = "";
                Artist = "";
                SortArtist = "";
                ArtistUrl = "";
                Album = "";
                SortAlbum = "";
                AlbumArtist = "";
                SortAlbumArtist = "";
                Genre = "";
                Composer = "";
                Lyricist = "";
                TrackNumber = "";
                TotalTracks = "";
                ReleaseYear = "";
                Import = "";
                Duration = "";
                MilliSecond = "";
                JacketPath = "";

                // Lyrics/LinerNotes を持っているなら同様に
                LyricsPath = "";
                LinerNotesPath = "";

                // ★重要：FileType は残す（OMA3 が必須という要件）
                if (string.IsNullOrWhiteSpace(FileType))
                    FileType = "OMA3";

                // JacketMode は Picture 強制でも良いが、JacketPath を消すので Auto でOK
                JacketMode = "Auto";
                LyricsMode = "Auto";
                LinerNotesMode = "Auto";
            }
        }

        public sealed class InputJob
        {
            public int Index { get; init; }
            // メタデータ取得に使う “本来の入力”
            public string OriginPath { get; init; } = "";

            // 実際に traconv に渡す “作業用入力”（WAV化したらこちらが変わる）
            public string WorkPath { get; set; } = "";

            // フォルダ入力時に、出力側で構造を再現するための情報（任意）
            public string? RootFolder { get; init; } = "";
            public string? RelativePath { get; init; } = "";
            // 表示名 (ハッシュを含めないようにする)
            public string DisplayName { get; init; } = "";

            public bool UserCancelled { get; set; } = false;

            public WalkmanMeta Meta { get; } = new WalkmanMeta();
        }

        public sealed class Nus3BankEncodeStreamSetting
        {
            public int SourceIndex { get; set; }
            public string StreamName { get; set; } = "";
            public int? LoopStart { get; set; }
            public int? LoopEnd { get; set; }
        }

        public class Generic
        {
            /// <summary>
            /// インデックス整合の“唯一の真実”。Origin(元)とWork(処理用/WAV化後など)をペアで保持する。
            /// </summary>
            public static List<InputJob> InputJobs { get; set; } = [];
            public static string? LoadFolderRootPath = null;

            public static void BuildInputJobsFromPaths(string[] openPaths, string[] originPaths)
            {
                if (openPaths is null) throw new ArgumentNullException(nameof(openPaths));
                if (originPaths is null) throw new ArgumentNullException(nameof(originPaths));
                if (openPaths.Length != originPaths.Length)
                    throw new InvalidOperationException($"Open/Origin length mismatch: {openPaths.Length} vs {originPaths.Length}");

                FormMain.DebugInfo($"[InputJobs] Build requested. open={openPaths.Length}, origin={originPaths.Length}, root={LoadFolderRootPath ?? "(none)"}");
                InputJobs.Clear();

                for (int i = 0; i < openPaths.Length; i++)
                {
                    var job = new InputJob
                    {
                        Index = i,
                        OriginPath = originPaths[i],
                        WorkPath = openPaths[i],
                        RootFolder = LoadFolderRootPath,
                        RelativePath = (!string.IsNullOrEmpty(LoadFolderRootPath)) ? Path.GetRelativePath(LoadFolderRootPath, originPaths[i]) : Path.GetFileName(originPaths[i]),
                        DisplayName = Path.GetFileName(originPaths[i]),
                    };

                    // ★ここで Walkman メタを初期投入
                    Utils.PopulateWalkmanMetaFromOrigin(job);

                    InputJobs.Add(job);
                }

                FormMain.DebugInfo($"[InputJobs] Build completed. jobs={InputJobs.Count}");
            }

            /// <summary>
            /// InputJobs → Open/Origin 配列へ同期（必要に応じて既存コード互換のため）
            /// </summary>
            public static void SyncPathsFromInputJobs()
            {
                OpenFilePaths = InputJobs.Select(j => j.WorkPath).ToArray();
                OriginOpenFilePaths = InputJobs.Select(j => j.OriginPath).ToArray();
                FormMain.DebugInfo($"[InputJobs] Synced paths from jobs. jobs={InputJobs.Count}");
            }

            /// <summary>
            /// 既存コードで OpenFilePaths を直接差し替えた場合に、InputJobs 側へ反映する
            /// </summary>
            public static void SyncJobsWorkPathsFromOpenFilePaths()
            {
                if (OpenFilePaths is null) return;
                if (InputJobs.Count != OpenFilePaths.Length)
                    throw new InvalidOperationException($"InputJobs/OpenFilePaths length mismatch: {InputJobs.Count} vs {OpenFilePaths.Length}");

                for (int i = 0; i < OpenFilePaths.Length; i++)
                {
                    InputJobs[i].WorkPath = OpenFilePaths[i];
                }

                FormMain.DebugInfo($"[InputJobs] Synced work paths from OpenFilePaths. jobs={InputJobs.Count}");
            }

            public static CancellationTokenSource cts = null!;

            public static bool Result = false;

            /// <summary>
            /// psp at3tool path string (res\psp_at3tool.exe)
            /// </summary>
            public static readonly string PSP_ATRAC3tool = Directory.GetCurrentDirectory() + @"\res\psp_at3tool.exe";
            /// <summary>
            /// ps3 at3tool path string (res\ps3_at3tool.exe)
            /// </summary>
            public static readonly string PS3_ATRAC3tool = Directory.GetCurrentDirectory() + @"\res\ps3_at3tool.exe";
            /// <summary>
            /// psv at9tool path string (res\psv_at9tool.exe)
            /// </summary>
            public static readonly string PSV_ATRAC9tool = Directory.GetCurrentDirectory() + @"\res\psv_at9tool.exe";
            /// <summary>
            /// ps4 at9tool path string (res\ps4_at9tool.exe)
            /// </summary>
            public static readonly string PS4_ATRAC9tool = Directory.GetCurrentDirectory() + @"\res\ps4_at9tool.exe";
            /// <summary>
            /// walkman traconv path string (res\traconv.exe)
            /// </summary>
            public static readonly string Walkman_TraConv = Directory.GetCurrentDirectory() + @"\res\traconv.exe";
            /// <summary>
            /// Open-source ATRAC encoder/decoder used only for MiniDisc SP (ATRAC1).
            /// </summary>
            public static readonly string ATRAC1tool = Directory.GetCurrentDirectory() + @"\res\atracdenc.exe";
            /// <summary>
            /// Progressフォームの動作を判定するための変数
            /// </summary>
            private static ProcessType _processFlag = ProcessType.None;
            public static ProcessType ProcessFlag
            {
                get => _processFlag;
                set
                {
                    if (_processFlag == value) return;
                    FormMain.DebugInfo($"[Process] {_processFlag} -> {value}");
                    _processFlag = value;
                }
            }
            //public static sbyte ProcessFlag = -1;
            public static int ProgressMax = 0;
            
            /// <summary>
            /// エンコードする際にループポイントを作成するかのフラグ
            /// </summary>
            public static bool lpcreate = false;
            public static string LPCSuffix = string.Empty;
            /// <summary>
            /// 変換設定ダイアログ用ループフラグ
            /// </summary>
            public static bool lpcreatev2 = false;
            public static int files = 0;

            public static bool[] MultipleFilesLoopOKFlags = [];
            public static int[] MultipleLoopStarts = [];
            public static int[] MultipleLoopEnds = [];
            public static bool LoopStartNG = false;
            public static bool LoopEndNG = false;
            public static bool IsLoopWarning = true;

            public static bool IsAT3LoopSound = false;
            public static bool IsAT9LoopSound = false;
            public static bool IsAT3LoopPoint = false;
            public static bool IsAT9LoopPoint = false;

            public static sbyte ReadedATRACFlag = -1;
            /// <summary>
            /// Toolstrip AT3,AT9,Walkmanのどれかを判定するための変数
            /// </summary>
            public static sbyte ATRACFlag = -1;
            public static string ATRACExt = "";
            public static sbyte TaskFlag = 0;
            public static bool IsWave = false;
            public static bool IsATRAC = false;
            public static bool IsNus3Bank = false;
            public static bool IsPlaybackNus3Bank = false;
            public static bool Nus3BankDecodeToFolder = false;
            public static bool Nus3BankExtractEmbedded = false;
            public static bool Nus3BankEncodeOutput = false;
            public static sbyte Nus3BankEncodeCodecFlag = 0;
            public static int Nus3BankEncodeSamplingRate = 0;
            public static List<Nus3BankEncodeStreamSetting> Nus3BankEncodeStreamSettings { get; set; } = [];
            public static List<string> Nus3BankPlaybackTempPaths { get; set; } = [];
            public static string[] Nus3BankPlaybackOriginPaths = null!;
            public static int Nus3BankOutputCount = 0;
            public static bool IsWalkman = false;
            public static bool IsMiniDisc = false;
            public static bool IsMiniDiscAtrac1Input = false;
            public static bool IsWalkmanOmaInput = false;
            public static bool IsPlaybackConversion = false;
            public static MiniDiscMode MiniDiscEncodeMode = MiniDiscMode.LP2;
            public static bool IsATRACLooped = false;
            public static bool LoopNG = false;

            /// <summary>
            /// AT3の変換メソッド判別
            /// </summary>
            public static bool IsAT3PS3 = false;
            public static ATRAC3ConsoleType ATRAC3ConsoleType;
            /// <summary>
            /// AT9の変換メソッド判別
            /// </summary>
            public static bool IsAT9PS4 = false;
            public static ATRAC9ConsoleType ATRAC9ConsoleType;
            /// <summary>
            /// ファイルをWaveに変換したかどうかを判別するための変数
            /// </summary>
            public static bool IsATW = false;
            /// <summary>
            /// 変換先の形式を判別するための変数
            /// </summary>
            public static sbyte WTAFlag = -1;
            /// <summary>
            /// 開いたファイルパスの格納用
            /// </summary>
            public static string[] OpenFilePaths = null!;

            public static string[] FolderOpenPaths = null!;
            public static string[] SubFolderOpenPaths = null!;
            /// <summary>
            /// フォルダーを読み込んだ場合はtrue
            /// </summary>
            public static bool IsLoadFolder = false;
            /// <summary>
            /// 開いたATRACパスの格納用
            /// </summary>
            public static string[] pATRACOpenFilePaths = null!;
            public static string[] ATAOpenFilePaths = null!;
            /// <summary>
            /// デフォルトのソースファイルパスの格納用
            /// </summary>
            public static string[] OriginOpenFilePaths = null!;

            //public static string[] OpenFilePathsWithMultiExt = null!;
            public static bool IsOpenMulti = false;
            public static string SavePath = null!;
            public static string FolderSavePath = "";
            public static string pATRACSavePath = null!;
            public static string pATRACFolderSavePath = null!;

            //public static int WTAmethod = -1;
            public static WTAType WTAmethod;
            public static string WTAFmt = null!;
            

            public static string DecodeParamAT3 = "at3tool -d $InFile $OutFile";
            public static string DecodeParamAT9 = "at9tool -d $InFile $OutFile";
            public static string DecodeParamWalkman = "traconv --Convert --FileType WAV --Output $OutFile $InFile";
            public static string EncodeParamAT3 = "";
            public static string EncodeParamAT3_OLD = "";
            public static string EncodeParamAT9 = "";
            public static string EncodeParamAT9_OLD = "";
            public static string EncodeParamWalkman = "";
            public static string WalkmanEveryFilter = "";
            public static string WalkmanMultiConvFmt = "";
            public static string WalkmanMultiConvExt = "";

            public static string? CurrentWalkmanInputFile;

            public static string Log = string.Empty;
            public static Exception GlobalException = null!;
            public static Exception CommonException = null!;
            public static bool LPCException = false;

            public static bool IsLPCStreamingReloaded = false;
            public static long LPCTotalSamples = 0;
            public static LPCPlaybackMethodType LPCPlaybackMethod;

            public static bool IsPlaybackATRAC = false;
            /// <summary>
            /// ATRACメタデータ情報設定
            /// </summary>
            public static int[] ATRACMetadataBuffers = null!;
            /// <summary>
            /// ATRACメタデータ情報設定 (複数ファイル)
            /// </summary>
            public static int[,] ATRACMultiMetadataBuffer = null!;
            public static string ATRACEncodeSourceTempPath = "";
            /// <summary>
            /// 設定ファイルエラー検知用変数 
            /// </summary>
            public static bool IsConfigError = false;
            /// <summary>
            /// ダウンロード機能用変数
            /// </summary>
            public static bool IsDownloading = false;
            public static string DownloadedStatus = "";
            public static int DownloadProgress = 0;

            public static bool ApplicationPortable = false;
            public static string? GitHubLatestVersion;
        }

        public class Utils
        {
            private static readonly HashSet<string> SupportedInputExtensions = new(StringComparer.OrdinalIgnoreCase)
            {
                ".wav", ".mp3", ".m4a", ".aac", ".aiff", ".alac", ".flac", ".ogg", ".opus", ".wma",
                ".at3", ".at9", ".aea", ".oma", ".nus3bank", ".nub2", ".dsf", ".dff"
            };

            /// <summary>
            /// Process.Start: Open URI for .NET
            /// </summary>
            /// <param name="URI">http://~ または https://~ から始まるウェブサイトのURL</param>
            public static void OpenURI(string URI)
            {
                if (!Uri.TryCreate(URI, UriKind.Absolute, out Uri? uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    FormMain.DebugWarn($"[URI] Open skipped because the URI is invalid or unsupported. uri={URI}");
                    return;
                }

                try
                {
                    FormMain.DebugInfo($"[URI] Opening: {uri.AbsoluteUri}");
                    using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
                    {
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    FormMain.DebugError($"[URI] Open failed. uri={uri.AbsoluteUri}, error={ex}");
                }
            }

            /// <summary>
            /// 現在の時刻を取得する
            /// </summary>
            /// <returns>YYYY-MM-DD-HH-MM-SS (例：2000-01-01-00-00-00)</returns>
            public static string SFDRandomNumber()
            {
                DateTime dt = DateTime.Now;
                return dt.Year + "-" + dt.Month + "-" + dt.Day + "-" + dt.Hour + "-" + dt.Minute + "-" + dt.Second;
            }

            public static string[] GetFolderAllFiles(string folderPath)
            {
                return Directory
                    .EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
                    .Where(IsSupportedInputPath)
                    .ToArray();
            }

            public static bool IsSupportedInputPath(string path)
            {
                return !string.IsNullOrWhiteSpace(path) && SupportedInputExtensions.Contains(Path.GetExtension(path));
            }

            /// <summary>
            /// Returns a destination directory below outputRoot while preserving an
            /// InputJob's relative source directory. Invalid/rooted/traversal paths
            /// safely fall back to outputRoot.
            /// </summary>
            public static string GetSafeNestedOutputDirectory(string outputRoot, InputJob job)
            {
                if (string.IsNullOrWhiteSpace(outputRoot))
                    throw new ArgumentException("Output root is empty.", nameof(outputRoot));
                if (job is null)
                    throw new ArgumentNullException(nameof(job));

                string root = Path.GetFullPath(outputRoot);
                string relativePath = string.IsNullOrWhiteSpace(job.RelativePath)
                    ? Path.GetFileName(job.OriginPath)
                    : job.RelativePath;

                if (Path.IsPathRooted(relativePath))
                    return root;

                string relativeDirectory = Path.GetDirectoryName(relativePath) ?? string.Empty;
                string candidate = Path.GetFullPath(Path.Combine(root, relativeDirectory));
                string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

                return candidate.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                       candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                    ? candidate
                    : root;
            }

            /*public static void GetFolderAllFiles(string FolderPath)
            {
                Generic.FolderOpenPaths = FolderPath.Split('/');
                uint filecount = 0, subfoldercount = 0;

                // フォルダ内のすべてのファイルを取得
                string[] files = Directory.GetFiles(FolderPath);
                List<string> lst = [.. files];
                if (Generic.SubFolderOpenPaths is not null && Generic.SubFolderOpenPaths.Length != 0)
                {
                    Generic.OpenFilePaths = Generic.OpenFilePaths.Concat(lst.ToArray()).ToArray();
                    Generic.OriginOpenFilePaths = Generic.OriginOpenFilePaths.Concat(lst.ToArray()).ToArray();
                }
                else
                {
                    Generic.OpenFilePaths = lst.ToArray();
                    Generic.OriginOpenFilePaths = lst.ToArray();
                }

                foreach (string file in files)
                {
                    Debug.WriteLine($"ファイル: {Path.GetFileName(file)}");
                    filecount++;
                }
                
                // フォルダ内のすべてのサブディレクトリを取得
                string[] directories = Directory.GetDirectories(FolderPath);
                List<string> dlst = [.. directories];

                if (Generic.SubFolderOpenPaths is not null && directories.Length != 0)
                {
                    
                    Generic.SubFolderOpenPaths = Generic.SubFolderOpenPaths.Concat(dlst.ToArray()).ToArray();
                }
                else
                {
                    if (dlst.Count != 0)
                    {
                        Generic.SubFolderOpenPaths = dlst.ToArray();
                    }
                    
                }
                    

                foreach (string directory in directories)
                {
                    Debug.WriteLine($"サブフォルダ: {Path.GetFileName(directory)}");
                    subfoldercount++;
                    // 再帰的に呼び出す
                    GetFolderAllFiles(directory);
                }
            }*/

            /// <summary>
            /// 指定したディレクトリ内のファイルも含めてディレクトリを削除する
            /// </summary>
            /// <param name="targetDirectoryPath">削除するディレクトリのパス</param>
            public static void DeleteDirectory(string targetDirectoryPath)
            {
                if (string.IsNullOrWhiteSpace(targetDirectoryPath))
                {
                    FormMain.DebugWarn("[File] DeleteDirectory skipped: empty path.");
                    return;
                }
                if (!Directory.Exists(targetDirectoryPath))
                {
                    FormMain.DebugWarn($"[File] DeleteDirectory skipped: not found. path={targetDirectoryPath}");
                    return;
                }

                FormMain.DebugInfo($"[File] DeleteDirectory started. path={targetDirectoryPath}");

                // 再試行回数と間隔（現実的に効く設定）
                const int maxRetry = 20;
                const int delayMs = 50;

                // まず属性を正規化（ディレクトリも含めて）
                try { RemoveReadonlyAttribute(new DirectoryInfo(targetDirectoryPath)); } catch { /* ignore */ }

                for (int attempt = 1; attempt <= maxRetry; attempt++)
                {
                    try
                    {
                        // ファイルを先に消す（下位から消す）
                        foreach (var filePath in Directory.EnumerateFiles(targetDirectoryPath, "*", SearchOption.AllDirectories))
                        {
                            try
                            {
                                File.SetAttributes(filePath, FileAttributes.Normal);
                                File.Delete(filePath);
                            }
                            catch (IOException ioe)
                            {
                                // ロック等。次のリトライへ
                                FormMain.DebugError($"IOException: {filePath}\n{ioe}");
                            }
                            catch (UnauthorizedAccessException uae)
                            {
                                // アクセス権や一時ロック。次のリトライへ
                                FormMain.DebugError($"UnauthorizedAccessException: {filePath}\n{uae}");
                            }
                        }

                        // ディレクトリを消す（再帰）
                        Directory.Delete(targetDirectoryPath, recursive: true);
                        FormMain.DebugInfo($"[File] DeleteDirectory completed. path={targetDirectoryPath}");
                        return; // 成功
                    }
                    catch (IOException)
                    {
                        Thread.Sleep(delayMs);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        Thread.Sleep(delayMs);
                    }
                }

                // ここまで来たら、かなり頑固に掴まれている。
                // 例外にして呼び出し側で MessageBox などに出した方が原因究明が早いです。
                FormMain.DebugError($"[File] DeleteDirectory failed after retries. path={targetDirectoryPath}");
                throw new IOException($"Failed to delete directory after retries: {targetDirectoryPath}");
            }

            public static void TryDeleteDirectoryContents(string dir)
            {
                if (!Directory.Exists(dir))
                {
                    FormMain.DebugWarn($"[File] TryDeleteDirectoryContents skipped: not found. path={dir}");
                    return;
                }

                FormMain.DebugInfo($"[File] TryDeleteDirectoryContents started. path={dir}");

                // ファイルを消せるだけ消す（ロックは無視）
                foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch (IOException)
                    {
                        // 他プロセスが掴んでいる → 残す
                        FormMain.DebugWarn($"[File] Delete skipped: locked. path={file}");
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // 権限/ロック → 残す
                        FormMain.DebugWarn($"[File] Delete skipped: unauthorized. path={file}");
                    }
                }

                // 空になったディレクトリだけ消す（下から順に）
                var subDirs = Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories)
                    .OrderByDescending(d => d.Length);
                foreach (var d in subDirs)
                {
                    try { Directory.Delete(d, recursive: false); } catch { /* 残す */ }
                }

                FormMain.DebugInfo($"[File] TryDeleteDirectoryContents completed. path={dir}");
            }

            /// <summary>
            /// 指定したディレクトリ内のファイルのみを削除する
            /// </summary>
            /// <param name="targetDirectoryPath">削除するディレクトリのパス</param>
            public static void DeleteDirectoryFiles(string targetDirectoryPath)
            {
                if (!Directory.Exists(targetDirectoryPath))
                {
                    FormMain.DebugWarn($"[File] DeleteDirectoryFiles skipped: not found. path={targetDirectoryPath}");
                    return;
                }

                try
                {
                    FormMain.DebugInfo($"[File] DeleteDirectoryFiles started. path={targetDirectoryPath}");
                    DirectoryInfo di = new(targetDirectoryPath);
                    FileInfo[] fi = di.GetFiles();
                    foreach (var file in fi)
                    {
                        TryDeleteFileWithRetry(file.FullName);
                    }
                    FormMain.DebugInfo($"[File] DeleteDirectoryFiles completed. path={targetDirectoryPath}, files={fi.Length}");
                }
                catch (IOException ioe)
                {
                    FormMain.DebugError($"IOException: {targetDirectoryPath}\n{ioe}");
                }
                catch (UnauthorizedAccessException uae)
                {
                    FormMain.DebugError($"UnauthorizedAccessException: {targetDirectoryPath}\n{uae}");
                }
                return;
            }

            private static void TryDeleteFileWithRetry(string filePath)
            {
                const int maxRetry = 20;
                const int delayMs = 50;

                for (int attempt = 1; attempt <= maxRetry; attempt++)
                {
                    try
                    {
                        if (!File.Exists(filePath))
                        {
                            return;
                        }

                        File.SetAttributes(filePath, FileAttributes.Normal);
                        File.Delete(filePath);
                        return;
                    }
                    catch (IOException ioe)
                    {
                        if (attempt == maxRetry)
                        {
                            FormMain.DebugError($"IOException: {filePath}\n{ioe}");
                            return;
                        }

                        Thread.Sleep(delayMs);
                    }
                    catch (UnauthorizedAccessException uae)
                    {
                        if (attempt == maxRetry)
                        {
                            FormMain.DebugError($"UnauthorizedAccessException: {filePath}\n{uae}");
                            return;
                        }

                        Thread.Sleep(delayMs);
                    }
                }
            }

            private static void TryDeleteDirectoryWhenEmpty(string directoryPath)
            {
                try
                {
                    if (Directory.Exists(directoryPath))
                    {
                        Directory.Delete(directoryPath, recursive: false);
                    }
                }
                catch (IOException ioe)
                {
                    FormMain.DebugError($"IOException: {directoryPath}\n{ioe}");
                }
                catch (UnauthorizedAccessException uae)
                {
                    FormMain.DebugError($"UnauthorizedAccessException: {directoryPath}\n{uae}");
                }
            }

            /// <summary>
            /// ファイル、フォルダの属性を解除
            /// </summary>
            /// <param name="dirInfo"></param>
            public static void RemoveReadonlyAttribute(DirectoryInfo dirInfo)
            {
                //基のフォルダの属性を変更
                if ((dirInfo.Attributes & FileAttributes.ReadOnly) ==
                    FileAttributes.ReadOnly)
                    dirInfo.Attributes = FileAttributes.Normal;
                //フォルダ内のすべてのファイルの属性を変更
                foreach (FileInfo fi in dirInfo.GetFiles())
                    if ((fi.Attributes & FileAttributes.ReadOnly) ==
                        FileAttributes.ReadOnly)
                        fi.Attributes = FileAttributes.Normal;
                //サブフォルダの属性を回帰的に変更
                foreach (DirectoryInfo di in dirInfo.GetDirectories())
                    RemoveReadonlyAttribute(di);
            }

            public static void SetWTAFormat(int WTAFlag)
            {
                Generic.WTAFmt = WTAFlag switch
                {
                    // AAC
                    0 => ".m4a",
                    // AIFF
                    1 => ".aiff",
                    // ALAC
                    2 => ".alac",
                    // FLAC
                    3 => ".flac",
                    // MP3
                    4 => ".mp3",
                    // WAV
                    5 => ".wav",
                    // OGG
                    6 => ".ogg",
                    _ => ".mp3",
                };
            }

            public static string LogSplit(string log)
            {
                if (string.IsNullOrWhiteSpace(log))
                    return string.Empty;

                int pos = log.IndexOf("SCEI", StringComparison.Ordinal);
                return (pos >= 0 ? log[..pos] : log).Trim();
            }

            /// <summary>
            /// 完了後に保存先のフォルダを開く
            /// </summary>
            /// <param name="Fullpath">フォルダのフルパス</param>
            /// <param name="Flag">フラグ</param>
            public static void ShowFolder(string Fullpath, bool Flag = true)
            {
                if (!Flag)
                {
                    FormMain.DebugInfo($"[Shell] ShowFolder skipped by setting. path={Fullpath}");
                    return;
                }

                try
                {
                    string fullPath = Path.GetFullPath(Fullpath);
                    FormMain.DebugInfo($"[Shell] ShowFolder requested. path={fullPath}");
                    using Process? process = Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{fullPath}\"",
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    FormMain.DebugWarn($"[Shell] ShowFolder failed. path={Fullpath}, error={ex.Message}");
                }
            }

            /// <summary>
            /// 該当ファイルが存在する場合は削除
            /// </summary>
            /// <param name="path">ファイルの場所</param>
            public static void CheckExistsFile(string path)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    return;
                }
                else
                {
                    return;
                }
            }

            public static void ATWCheck(bool flag)
            {
                if (flag)
                {
                    // Only a completed import owns these WAVs. Other files can predate this batch.
                    string folder = Path.Combine(Directory.GetCurrentDirectory(), "_tempAudio");
                    if (Directory.Exists(folder))
                    {
                        foreach (var job in Generic.InputJobs)
                        {
                            if (!string.Equals(Path.GetDirectoryName(job.WorkPath), folder, StringComparison.OrdinalIgnoreCase) ||
                                !string.Equals(Path.GetExtension(job.WorkPath), ".wav", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(job.WorkPath, job.OriginPath, StringComparison.OrdinalIgnoreCase))
                                continue;
                            TryDeleteFileWithRetry(job.WorkPath);
                        }
                        TryDeleteDirectoryWhenEmpty(folder);
                    }
                }
                Generic.IsOpenMulti = false;
                Generic.IsATW = false;
            }

            public static string ATWSuffix()
            {
                Config.Load(xmlpath);
                if (GetBool("Save_DeleteHzSuffix"))
                {
                    return string.Empty;
                }
                else
                {
                    return Generic.WTAmethod switch
                    {
                        WTAType.Hz44100 => "_44.1k",
                        WTAType.Hz48000 => "_48k",
                        WTAType.Hz8000 => "_8k",
                        WTAType.Hz12000 => "_12k",
                        WTAType.Hz16000 => "_16k",
                        WTAType.Hz24000 => "_24k",
                        WTAType.Hz32000 => "_32k",
                        _ => string.Empty,
                    };
                }
            }

            public static string MakeUniquePath(string fullPath)
            {
                if (!File.Exists(fullPath)) return fullPath;

                string dir = Path.GetDirectoryName(fullPath)!;
                string name = Path.GetFileNameWithoutExtension(fullPath);
                string ext = Path.GetExtension(fullPath);

                for (int i = 2; i < 10000; i++)
                {
                    string cand = Path.Combine(dir, $"{name} ({i}){ext}");
                    if (!File.Exists(cand)) return cand;
                }

                return Path.Combine(dir, $"{name}_{Guid.NewGuid():N}{ext}");
            }

            public static string MakeTempUniqueName(string originPathOrName, int index, string newExt)
            {
                // originPathOrName はフルパスでもファイル名でもOK
                string stem = Path.GetFileNameWithoutExtension(originPathOrName);

                // 連番で一意化（ハッシュは使わない）
                return $"{stem}__{index:D4}{newExt}";
            }

            public static string MakeTempUniquePath(string tempDir, string originPathOrName, int index, string newExt)
            {
                return Path.Combine(tempDir, MakeTempUniqueName(originPathOrName, index, newExt));
            }

            private static string MakeTempBaseName(string originPath)
            {
                // 表示用ではない（内部ファイル名専用）
                var stem = Path.GetFileNameWithoutExtension(originPath);

                var bytes = System.Text.Encoding.UTF8.GetBytes(originPath);
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)).Substring(0, 8);

                return $"{stem}__{hash}";
            }

            public static string MakeNonCollidingPath(string desiredPath)
            {
                if (!File.Exists(desiredPath)) return desiredPath;

                string dir = Path.GetDirectoryName(desiredPath)!;
                string name = Path.GetFileNameWithoutExtension(desiredPath);
                string ext = Path.GetExtension(desiredPath);

                int n = 1;
                while (true)
                {
                    string p = Path.Combine(dir, $"{name}({n}){ext}");
                    if (!File.Exists(p)) return p;
                    n++;
                }
            }

            public static string EnsureDirectory(string dir)
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }

            public static string MakeUniqueDestPath(string destDir, string baseName, string ext)
            {
                string candidate = Path.Combine(destDir, baseName + ext);
                if (!File.Exists(candidate)) return candidate;

                for (int i = 1; ; i++)
                {
                    string c = Path.Combine(destDir, $"{baseName}({i}){ext}");
                    if (!File.Exists(c)) return c;
                }
            }

            /// <summary>
            /// 32bit環境、または64bit環境で64bitアプリケーションのインストールした場合
            /// </summary>
            /// <returns></returns>
            public static bool OpenMGCheck64()
            {
                List<string> ret = [];

                string uninstall_path = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
                Microsoft.Win32.RegistryKey uninstall = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(uninstall_path, false)!;
                if (uninstall != null)
                {
                    foreach (string subKey in uninstall.GetSubKeyNames())
                    {
                        string appName = null!;
                        Microsoft.Win32.RegistryKey appkey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(uninstall_path + "\\" + subKey, false)!;

                        if (appkey.GetValue("DisplayName") != null)
                            appName = appkey.GetValue("DisplayName")!.ToString()!;
                        else
                            appName = subKey;

                        ret.Add(appName);
                    }

                    foreach (var item in ret)
                    {
                        if (item is not null && item.Contains("Sony Media Library Earth"))
                        {
                            return true;
                        }
                        else
                        {
                            continue;
                        }
                    }
                    return false;
                }
                else
                {
                    return false;
                }
            }

            /// <summary>
            /// 64bit環境で32bitアプリケーションをインストールした場合
            /// </summary>
            /// <returns></returns>
            public static bool OpenMGCheck64_32()
            {
                List<string> ret = [];

                string uninstall_path = "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
                Microsoft.Win32.RegistryKey uninstall = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(uninstall_path, false)!;
                if (uninstall != null)
                {
                    foreach (string subKey in uninstall.GetSubKeyNames())
                    {
                        string appName = null!;
                        Microsoft.Win32.RegistryKey appkey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(uninstall_path + "\\" + subKey, false)!;

                        if (appkey.GetValue("DisplayName") != null)
                            appName = appkey.GetValue("DisplayName")!.ToString()!;
                        else
                            appName = subKey;

                        ret.Add(appName);
                    }

                    foreach (var item in ret)
                    {
                        if (item is not null && item.Contains("Sony Media Library Earth"))
                        {
                            return true;
                        }
                        else
                        {
                            continue;
                        }
                    }
                    return false;
                }
                else
                {
                    return false;
                }
            }

            public static void CreateExceptionLog(Exception ex, bool FolderOpen, IWin32Window? owner = null)
            {
                FormMain.DebugError($"[Exception] {ex.GetType().Name}: {ex.Message}");
                string logname = @"Exception_" + Utils.SFDRandomNumber() + @".log";
                GenerateLog(logname, Utils.SFDRandomNumber() + @": " + ex.Message + "\n\nSource:\n" + ex.Source + "\n\nStack trace:\n" + ex.StackTrace + "\n\nEOF.\n");
                MessageBox.Show(owner, "An unexpected error has occurred.\nThe log file was output to the same location as the application directory.", Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                ShowFolder(Directory.GetCurrentDirectory() + @"\Logs\" + logname, FolderOpen);
            }

            public static void GenerateLog(string Logfilename, string Logs)
            {
                if (string.IsNullOrWhiteSpace(Logfilename) || string.IsNullOrWhiteSpace(Logs))
                {
                    return;
                }
                if (!Directory.Exists(Directory.GetCurrentDirectory() + @"\Logs\"))
                {
                    Directory.CreateDirectory(Directory.GetCurrentDirectory() + @"\Logs\");
                }
                FormMain.DebugInfo($"[LogFile] Writing log. file={Logfilename}");
                using var stream = new StreamWriter(Directory.GetCurrentDirectory() + @"\Logs\" + Logfilename, true, Encoding.UTF8) { AutoFlush = true };
                stream.WriteLine(Logs);
                stream.Close();

                return;
            }

            public static void PictureboxImageDispose(PictureBox pictureBox)
            {
                Image? image = pictureBox.Image;
                pictureBox.Image = null;
                pictureBox.ImageLocation = null;
                image?.Dispose();
            }

            public static bool GetATRACLooped(int[] ATRACBuffers, int[] LoopsBuffers)
            {
                return ATRACBuffers is { Length: 3 } &&
                    TryCopyLoop(ATRACBuffers[0], ATRACBuffers[1], LoopsBuffers);
            }

            public static bool GetATRACLoopedMulti(string[] ATRACFiles, int[,] MultiATRACBuffers, int[] LoopsBuffers, uint pos)
            {
                return ATRACFiles != null && MultiATRACBuffers != null &&
                    MultiATRACBuffers.GetLength(0) == ATRACFiles.Length && MultiATRACBuffers.GetLength(1) == 3 &&
                    pos < ATRACFiles.Length &&
                    TryCopyLoop(MultiATRACBuffers[pos, 0], MultiATRACBuffers[pos, 1], LoopsBuffers);
            }

            private static bool TryCopyLoop(int start, int end, int[] loop)
            {
                if (loop is not { Length: 2 } || start < 0 || end <= start) return false;
                loop[0] = start;
                loop[1] = end;
                return true;
            }

            internal static bool HasSfhRiffHeader(ReadOnlySpan<byte> header, long fileLength)
            {
                if (header.Length < 28 || !header[..4].SequenceEqual("\0SFH"u8) ||
                    !header.Slice(16, 4).SequenceEqual("RIFF"u8) || !header.Slice(24, 4).SequenceEqual("WAVE"u8))
                    return false;
                long size = BinaryPrimitives.ReadUInt32BigEndian(header[8..]);
                return size >= 12 && size <= fileLength - 16 &&
                    BinaryPrimitives.ReadUInt32LittleEndian(header[20..]) + 8L == size;
            }

            public static bool ReadMetadatas(string ATRACfile, int[] buffers)
            {
                if (buffers is not { Length: 3 } || Generic.ReadedATRACFlag is not (0 or 1)) return false;
                Span<byte> header = stackalloc byte[0x98];
                try
                {
                    using var file = new FileStream(ATRACfile, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);
                    if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) != header.Length)
                        return false;
                    if (HasSfhRiffHeader(header, file.Length))
                    {
                        header[16..].CopyTo(header);
                        file.ReadExactly(header[^16..]);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    FormMain.DebugWarn($"[ATRAC] Cannot read metadata. path={ATRACfile}, error={ex.Message}");
                    return false;
                }

                if (!header[..4].SequenceEqual("RIFF"u8) || !header.Slice(8, 4).SequenceEqual("WAVE"u8))
                    return false;

                int rate = BinaryPrimitives.ReadUInt16LittleEndian(header[24..]);
                bool atrac3 = Generic.ReadedATRACFlag == 0;
                bool ps3 = rate switch { 44100 => false, 48000 => true, _ => Generic.IsAT3PS3 };
                // ATRAC3 (0x0270) has a shorter fmt chunk than ATRAC3plus.
                // Use the real fmt/fact lengths when present; older headers may omit fact.
                int chunk = atrac3 && !ps3 ? 88 : 92;
                int fmtLength = BinaryPrimitives.ReadInt32LittleEndian(header[16..]);
                if (header.Slice(12, 4).SequenceEqual("fmt "u8) && fmtLength is 32 or 52)
                {
                    int fact = 20 + fmtLength;
                    int factLength = BinaryPrimitives.ReadInt32LittleEndian(header[(fact + 4)..]);
                    if (header.Slice(fact, 4).SequenceEqual("fact"u8) && factLength is 8 or 12)
                        chunk = fact + 8 + factLength;
                }
                int delay = atrac3 ? (ps3 ? 3271 : 2459) : rate switch
                {
                    12000 => 64,
                    24000 => 128,
                    48000 => 256,
                    _ => 0
                };
                if (delay == 0) return false;

                ReadOnlySpan<byte> id = header.Slice(chunk, 4);
                if (id.SequenceEqual("smpl"u8))
                {
                    // smpl uses an inclusive end; the application uses an exclusive end.
                    buffers[0] = BinaryPrimitives.ReadInt32LittleEndian(header[(chunk + 52)..]) - delay;
                    buffers[1] = BinaryPrimitives.ReadInt32LittleEndian(header[(chunk + 56)..]) - (delay - 1);
                }
                else if (id.SequenceEqual("data"u8))
                {
                    buffers[0] = buffers[1] = 0;
                }
                else return false;

                buffers[2] = rate;
                return true;
            }

            public static bool ReadMetadatasMulti(string[] ATRACfile, int[,] mbuffer)
            {
                if (ATRACfile == null || mbuffer == null || mbuffer.GetLength(0) != ATRACfile.Length ||
                    mbuffer.GetLength(1) != 3) return false;

                int[] metadata = new int[3];
                for (int i = 0; i < ATRACfile.Length; i++)
                {
                    if (!ReadMetadatas(ATRACfile[i], metadata)) return false;
                    mbuffer[i, 0] = metadata[0];
                    mbuffer[i, 1] = metadata[1];
                    mbuffer[i, 2] = metadata[2];
                }
                return true;
            }

            /// <summary>
            /// ATRAC変換時にエラーがないかチェック
            /// </summary>
            /// <param name="sourceSampleRate">今現在読み込まれているファイルのサンプリング周波数</param>
            /// <returns>false: エラーなし<br />true: エラーあり</returns>
            public static bool CheckATRACFormatError(int sourceSampleRate)
            {
                try
                {
                    Config.Load(xmlpath);
                    int ConfigAT9SampleRate = Utils.GetInt("ATRAC9_SamplingValue");

                    if (Generic.ReadedATRACFlag == 0) // ATRAC3
                    {
                        if (Generic.IsAT3PS3) // PS3
                        {
                            if (sourceSampleRate == 48000)
                            {
                                return false;
                            }
                            else
                            {
                                return true;
                            }
                        }
                        else // PSP
                        {
                            if (sourceSampleRate == 44100)
                            {
                                return false;
                            }
                            else
                            {
                                return true;
                            }
                        }
                    }
                    else if (Generic.ReadedATRACFlag == 1) // ATRAC9
                    {
                        if (Generic.IsAT9PS4) // PS4
                        {
                            switch (sourceSampleRate)
                            {
                                case 8000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 12000:
                                    if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 12000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 16000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 24000:
                                    if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 24000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 32000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 44100:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 48000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                default:
                                    return true;
                            }
                        }
                        else // PSV
                        {
                            switch (sourceSampleRate)
                            {
                                case 8000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 12000:
                                    if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 12000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 16000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 24000:
                                    if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 24000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 32000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 44100:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                case 48000:
                                    if (ConfigAT9SampleRate == 48000)
                                    {
                                        return false;
                                    }
                                    else
                                    {
                                        return true;
                                    }
                                default:
                                    return true;
                            }
                        }
                    }
                    else
                    {
                        if (Generic.ATRACFlag == 0)
                        {
                            if (Generic.IsAT3PS3) // PS3
                            {
                                if (sourceSampleRate == 48000)
                                {
                                    return false;
                                }
                                else
                                {
                                    return true;
                                }
                            }
                            else // PSP
                            {
                                if (sourceSampleRate == 44100)
                                {
                                    return false;
                                }
                                else
                                {
                                    return true;
                                }
                            }
                        }
                        else if (Generic.ATRACFlag == 1)
                        {
                            if (Generic.IsAT9PS4) // PS4
                            {
                                switch (sourceSampleRate)
                                {
                                    case 8000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 12000:
                                        if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 12000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 16000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 24000:
                                        if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 24000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 32000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 44100:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 48000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    default:
                                        return true;
                                }
                            }
                            else // PSV
                            {
                                switch (sourceSampleRate)
                                {
                                    case 8000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 12000:
                                        if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 12000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 16000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 24000:
                                        if (ConfigAT9SampleRate == 48000 || ConfigAT9SampleRate == 24000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 32000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 44100:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    case 48000:
                                        if (ConfigAT9SampleRate == 48000)
                                        {
                                            return false;
                                        }
                                        else
                                        {
                                            return true;
                                        }
                                    default:
                                        return true;
                                }
                            }
                        }
                        else
                        {
                            return true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Utils.CreateExceptionLog(ex, true);
                    return true;
                }

            }

            /// <summary>
            /// 設定ファイルを読み込む。存在しない場合や読み込み不能な場合は初期設定を作成する。
            /// </summary>
            /// <returns>設定ファイルを初期化した場合は true。</returns>
            public static bool LoadOrCreateConfig()
            {
                if (!File.Exists(xmlpath))
                {
                    FormMain.DebugWarn($"[Config] Config file not found. Creating default config. path={xmlpath}");
                    Config.Reset();
                    InitConfig();
                    FormMain.DebugInfo($"[Config] Default config created. path={xmlpath}");
                    return true;
                }

                try
                {
                    FormMain.DebugInfo($"[Config] Loading config. path={xmlpath}");
                    Config.Load(xmlpath);
                    bool upgraded = ApplyMissingDefaults();
                    if (!ValidateConfigValues(out string validationError))
                    {
                        throw new FormatException(validationError);
                    }

                    if (upgraded) Config.Save(xmlpath);
                    FormMain.DebugInfo($"[Config] Config loaded and validated. path={xmlpath}");
                    return false;
                }
                catch (Exception ex) when (ex is InvalidOperationException
                    or XmlException
                    or IOException
                    or UnauthorizedAccessException
                    or NotSupportedException
                    or FormatException
                    or NullReferenceException
                    or ArgumentException)
                {
                    FormMain.DebugError($"[Config] Config load failed. Resetting to default. path={xmlpath}, error={ex.Message}");
                    BackupInvalidConfig(ex);
                    Config.Reset();
                    InitConfig();
                    FormMain.DebugInfo($"[Config] Default config recreated after failure. path={xmlpath}");
                    return true;
                }
            }

            internal static bool ValidateConfigValues(out string error, ConfigEntry? candidate = null)
            {
                error = string.Empty;
                ConfigEntry entry = candidate ?? Config.Entry;

                string[] boolKeys =
                [
                    "ATRAC3_LoopSound",
                    "ATRAC3_LoopPoint",
                    "ATRAC3_LoopTime",
                    "ATRAC9_LoopSound",
                    "ATRAC9_LoopPoint",
                    "ATRAC9_LoopTime",
                    "ATRAC9_LoopList",
                    "ATRAC9_Advanced",
                    "ATRAC9_EncodeType",
                    "ATRAC9_AdvancedBand",
                    "ATRAC9_DualEncode",
                    "ATRAC9_SuperFrameEncode",
                    "ATRAC9_WideBand",
                    "ATRAC9_BandExtension",
                    "ATRAC9_LFE_SuperLowCut",
                    "LPC_Create",
                    "Walkman_EveryFmt",
                    "Walkman_Unattended",
                    "Walkman_FixSongInformation",
                    "Check_Update",
                    "HideSplash",

                    "ATRACEncodeSource",
                    "SplashImage",
                    "WindowDebug_BackgroundImage",
                    "Theme_FollowSystem",
                    "Save_IsManual",
                    "Save_IsSubfolder",
                    "Save_NestFolderSource",
                    "Save_DeleteHzSuffix",
                    "ShowFolder",
                    "LPCMultipleStreamAlwaysWASAPIorASIO",
                    "SmoothSamples",
                    "PlaybackATRAC",
                    "PlaybackNus3Bank",
                    "FasterATRAC",
                    "FixedConvert",
                    "ForceConvertWaveOnly",

                    "Debugmode"
                ];

                string[] requiredIntKeys =
                [
                    "ATRAC3_Console",
                    "ATRAC9_Console",
                    "ATRAC3_Bitrate",
                    "ATRAC9_Bitrate",
                    "ATRAC9_BitrateValue",
                    "ATRAC9_Sampling",
                    "ATRAC9_SamplingValue",
                    "Walkman_EveryFmt_OutputFmt",
                    "Walkman_EveryFmt_DecodeFmt",
                    "Walkman_LyricsMode",
                    "Walkman_LinerNotesMode",
                    "Walkman_JacketMode",
                    "MiniDisc_Mode",
                    "ToolStrip"
                ];

                string[] optionalIntKeys =
                [
                    "ATRAC9_EncodeTypeIndex",
                    "ATRAC9_NbandsIndex",
                    "ATRAC9_IsbandIndex",
                    "ConvertType"
                ];

                string[] requiredUIntKeys =
                [
                    "LPCPlaybackMethod",
                    "LPCMultipleStreamPlaybackMethod",
                    "DirectSoundBuffers",
                    "DirectSoundBuffersValue",
                    "DirectSoundLatency",
                    "DirectSoundLatencyValue",
                    "WASAPILatencyShared",
                    "WASAPILatencySharedValue",
                    "WASAPILatencyExclusived",
                    "WASAPILatencyExclusivedValue",

                ];

                string[] optionalDateKeys =
                [
                    "Walkman_Release",
                    "Walkman_Import"
                ];

                foreach (string key in boolKeys)
                {
                    if (!bool.TryParse(entry[key].Value, out _))
                    {
                        error = $"Invalid boolean config value: {key}";
                        return false;
                    }
                }

                foreach (string key in requiredIntKeys)
                {
                    if (!int.TryParse(entry[key].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        error = $"Invalid integer config value: {key}";
                        return false;
                    }
                }

                foreach (string key in optionalIntKeys)
                {
                    string value = entry[key].Value;
                    if (!string.IsNullOrWhiteSpace(value)
                        && !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        error = $"Invalid optional integer config value: {key}";
                        return false;
                    }
                }

                foreach (string key in requiredUIntKeys)
                {
                    if (!uint.TryParse(entry[key].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        error = $"Invalid unsigned integer config value: {key}";
                        return false;
                    }
                }

                foreach (string key in optionalDateKeys)
                {
                    string value = entry[key].Value;
                    if (!string.IsNullOrWhiteSpace(value)
                        && !DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out _))
                    {
                        error = $"Invalid date config value: {key}";
                        return false;
                    }
                }

                (string Key, int Minimum, int Maximum)[] rangedIntKeys =
                [
                    ("ATRAC3_Console", -1, 1),
                    ("ATRAC9_Console", -1, 1),
                    ("ATRAC3_Bitrate", 0, 15),
                    ("ATRAC9_Bitrate", 0, 19),
                    ("ATRAC9_BitrateValue", 36, 672),
                    ("ATRAC9_Sampling", 0, 2),
                    ("Walkman_EveryFmt_OutputFmt", 0, 8),
                    ("Walkman_EveryFmt_DecodeFmt", 0, 2),
                    ("Walkman_LyricsMode", 0, 4),
                    ("Walkman_LinerNotesMode", 0, 4),
                    ("Walkman_JacketMode", 0, 3),
                    ("MiniDisc_Mode", 0, 2),
                    ("ToolStrip", 0, 4)
                ];

                foreach ((string key, int minimum, int maximum) in rangedIntKeys)
                {
                    int value = int.Parse(entry[key].Value, CultureInfo.InvariantCulture);
                    if (value < minimum || value > maximum)
                    {
                        error = $"Config value is outside the supported range: {key}={value}";
                        return false;
                    }
                }

                (string Key, uint Maximum)[] rangedUIntKeys =
                [
                    ("LPCPlaybackMethod", 3),
                    ("LPCMultipleStreamPlaybackMethod", 2),
                    ("DirectSoundBuffers", 3),
                    ("DirectSoundLatency", 8),
                    ("WASAPILatencyShared", 7),
                    ("WASAPILatencyExclusived", 7),

                ];

                foreach ((string key, uint maximum) in rangedUIntKeys)
                {
                    uint value = uint.Parse(entry[key].Value, CultureInfo.InvariantCulture);
                    if (value > maximum && !(key == "LPCMultipleStreamPlaybackMethod" && value == 65535 &&
                        !bool.Parse(entry["LPCMultipleStreamAlwaysWASAPIorASIO"].Value)))
                    {
                        error = $"Config value is outside the supported range: {key}={value}";
                        return false;
                    }
                }

                int samplingValue = int.Parse(entry["ATRAC9_SamplingValue"].Value, CultureInfo.InvariantCulture);
                if (samplingValue is not (12000 or 24000 or 48000))
                {
                    error = $"Unsupported ATRAC9 sampling value: {samplingValue}";
                    return false;
                }

                int bitrateValue = int.Parse(entry["ATRAC9_BitrateValue"].Value, CultureInfo.InvariantCulture);
                int[] supportedBitrates = [36, 48, 60, 72, 84, 96, 120, 144, 168, 192, 240, 288, 300, 336, 360, 384, 420, 480, 504, 672];
                if (!supportedBitrates.Contains(bitrateValue))
                {
                    error = $"Unsupported ATRAC9 bitrate value: {bitrateValue}";
                    return false;
                }

                return true;
            }

            private static void BackupInvalidConfig(Exception ex)
            {
                string timestamp = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                string backupPath = $"{xmlpath}.invalid-{timestamp}";

                try
                {
                    if (File.Exists(xmlpath))
                    {
                        File.Move(xmlpath, backupPath, true);
                        FormMain.DebugWarn($"[Config] Invalid config moved to backup. backup={backupPath}");
                    }
                }
                catch (Exception moveEx)
                {
                    FormMain.DebugError($"[Config] Failed to move invalid config. backup={backupPath}, error={moveEx.Message}");
                    GenerateLog(
                        $"ConfigRecovery_{timestamp}.log",
                        $"Failed to move invalid config.\nSource: {xmlpath}\nBackup: {backupPath}\nLoad error: {ex}\nMove error: {moveEx}");

                    try
                    {
                        if (File.Exists(xmlpath))
                        {
                            File.Delete(xmlpath);
                            FormMain.DebugWarn($"[Config] Invalid config deleted after backup move failure. path={xmlpath}");
                        }
                    }
                    catch (Exception deleteEx)
                    {
                        FormMain.DebugError($"[Config] Failed to delete invalid config. path={xmlpath}, error={deleteEx.Message}");
                        GenerateLog(
                            $"ConfigRecovery_{timestamp}.log",
                            $"Failed to delete invalid config.\nSource: {xmlpath}\nDelete error: {deleteEx}");
                    }
                }

                GenerateLog(
                    $"ConfigRecovery_{timestamp}.log",
                    $"Invalid config was reset.\nSource: {xmlpath}\nBackup: {backupPath}\nLoad error: {ex}");
            }

            /// <summary>
            /// 設定ファイルに全てを書き出す
            /// </summary>
            public static void InitConfig()
            {
                ApplyMissingDefaults();
                Config.Save(xmlpath);
            }

            private static bool ApplyMissingDefaults()
            {
                bool changed = false;
                bool NeedsDefault(string key)
                {
                    if (Config.Entry.Find(key)?.Value != null) return false;
                    changed = true;
                    return true;
                }
                FormMain.DebugInfo("[Config] Applying default values for missing settings.");
                if (NeedsDefault("ATRAC3_Console")) // ATRAC3 コンソール (int)
                {
                    Config.Entry["ATRAC3_Console"].Value = "0";
                }
                if (NeedsDefault("ATRAC9_Console")) // ATRAC9 コンソール (int)
                {
                    Config.Entry["ATRAC9_Console"].Value = "0";
                }
                if (NeedsDefault("ATRAC3_Bitrate")) // ATRAC3 ビットレート (int)
                {
                    Config.Entry["ATRAC3_Bitrate"].Value = "7";
                }
                if (NeedsDefault("ATRAC9_Bitrate")) // ATRAC9 ビットレート (int)
                {
                    Config.Entry["ATRAC9_Bitrate"].Value = "7";
                }
                if (NeedsDefault("ATRAC9_BitrateValue")) // ATRAC9 ビットレート値 (kbps)
                {
                    int console = GetInt("ATRAC9_Console", 0);
                    int legacyIndex = GetInt("ATRAC9_Bitrate", 7);
                    int[] legacyPsvBitrates = [48, 60, 72, 84, 96, 120, 144, 168, 192, 256, 320];
                    int[] legacyPs4Bitrates = [48, 60, 72, 84, 96, 120, 144, 168, 192, 240, 256, 300, 320, 360, 384, 420, 504];
                    int[] legacyBitrates = console == 1 ? legacyPs4Bitrates : legacyPsvBitrates;
                    int migratedBitrate = legacyIndex >= 0 && legacyIndex < legacyBitrates.Length
                        ? legacyBitrates[legacyIndex]
                        : 168;
                    int[] supportedBitrates = console == 1
                        ? [36, 48, 60, 72, 84, 96, 120, 144, 168, 192, 240, 288, 300, 336, 360, 384, 420, 480, 504, 672]
                        : [36, 48, 60, 72, 84, 96, 120, 144, 168, 192];
                    if (!supportedBitrates.Contains(migratedBitrate))
                    {
                        FormMain.DebugWarn($"[Config] Unsupported legacy ATRAC9 bitrate was replaced. console={console}, bitrate={migratedBitrate}, replacement=168");
                        migratedBitrate = 168;
                    }
                    Config.Entry["ATRAC9_BitrateValue"].Value = migratedBitrate.ToString(CultureInfo.InvariantCulture);
                }
                if (NeedsDefault("ATRAC9_Sampling")) // ATRAC9 サンプリング周波数 (int)
                {
                    Config.Entry["ATRAC9_Sampling"].Value = "2";
                }
                if (NeedsDefault("ATRAC9_SamplingValue")) // ATRAC9 サンプリング周波数値 (int)
                {
                    Config.Entry["ATRAC9_SamplingValue"].Value = "48000";
                }
                if (NeedsDefault("ATRAC3_LoopSound"))　// ATRAC3 ループ (bool)
                {
                    Config.Entry["ATRAC3_LoopSound"].Value = "false";
                }
                if (NeedsDefault("ATRAC3_LoopPoint")) // ATRAC3 ループポイント (bool)
                {
                    Config.Entry["ATRAC3_LoopPoint"].Value = "false";
                }
                if (NeedsDefault("ATRAC3_LoopStart_Samples")) // ATRAC3 ループスタート (string)
                {
                    Config.Entry["ATRAC3_LoopStart_Samples"].Value = "";
                }
                if (NeedsDefault("ATRAC3_LoopEnd_Samples")) // ATRAC3 ループエンド (string)
                {
                    Config.Entry["ATRAC3_LoopEnd_Samples"].Value = "";
                }
                if (NeedsDefault("ATRAC3_LoopTime")) // ATRAC3 ループ回数指定 (bool)
                {
                    Config.Entry["ATRAC3_LoopTime"].Value = "false";
                }
                if (NeedsDefault("ATRAC3_LoopTimes")) // ATRAC3 ループ回数 (string)
                {
                    Config.Entry["ATRAC3_LoopTimes"].Value = "";
                }
                if (NeedsDefault("ATRAC9_LoopSound")) // ATRAC9 ループ (bool)
                {
                    Config.Entry["ATRAC9_LoopSound"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_LoopPoint"))  // ATRAC9 ループポイント (bool)
                {
                    Config.Entry["ATRAC9_LoopPoint"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_LoopStart_Samples")) // ATRAC9 ループスタート (string)
                {
                    Config.Entry["ATRAC9_LoopStart_Samples"].Value = "";
                }
                if (NeedsDefault("ATRAC9_LoopEnd_Samples")) // ATRAC9 ループエンド (string)
                {
                    Config.Entry["ATRAC9_LoopEnd_Samples"].Value = "";
                }
                if (NeedsDefault("ATRAC9_LoopTime")) // ATRAC9 ループ回数指定 (bool)
                {
                    Config.Entry["ATRAC9_LoopTime"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_LoopTimes")) // ATRAC9 ループ回数 (string)
                {
                    Config.Entry["ATRAC9_LoopTimes"].Value = "";
                }
                if (NeedsDefault("ATRAC9_LoopList")) // ATRAC9 ループリスト使用 (bool)
                {
                    Config.Entry["ATRAC9_LoopList"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_LoopListFile")) // ATRAC9 ループリストファイル (string)
                {
                    Config.Entry["ATRAC9_LoopListFile"].Value = "";
                }
                if (NeedsDefault("ATRAC9_Advanced")) // ATRAC9 高度な設定 (bool)
                {
                    Config.Entry["ATRAC9_Advanced"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_EncodeType")) // ATARC9 エンコード方式指定 (bool)
                {
                    Config.Entry["ATRAC9_EncodeType"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_EncodeTypeIndex")) // ATARC9 エンコード方式 (int)
                {
                    Config.Entry["ATRAC9_EncodeTypeIndex"].Value = "";
                }
                if (NeedsDefault("ATRAC9_AdvancedBand")) // ATRAC9 高度なバンド (bool)
                {
                    Config.Entry["ATRAC9_AdvancedBand"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_NbandsIndex")) // ATRAC9 NBand (int)
                {
                    Config.Entry["ATRAC9_NbandsIndex"].Value = "";
                }
                if (NeedsDefault("ATRAC9_IsbandIndex")) // ATRAC9 Isband (int)
                {
                    Config.Entry["ATRAC9_IsbandIndex"].Value = "";
                }
                if (NeedsDefault("ATRAC9_DualEncode")) // ATRAC9 デュアルエンコードモード (bool)
                {
                    Config.Entry["ATRAC9_DualEncode"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_SuperFrameEncode")) // ATRAC9 スーパーフレームエンコード (bool)
                {
                    Config.Entry["ATRAC9_SuperFrameEncode"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_WideBand")) // ATRAC9 WideBand (bool)
                {
                    Config.Entry["ATRAC9_WideBand"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_BandExtension")) // ATRAC9 BandExtension (bool)
                {
                    Config.Entry["ATRAC9_BandExtension"].Value = "false";
                }
                if (NeedsDefault("ATRAC9_LFE_SuperLowCut")) // ATRAC9 LFE (bool)
                {
                    Config.Entry["ATRAC9_LFE_SuperLowCut"].Value = "false";
                }
                if (NeedsDefault("LPC_Create")) // ループポイントクリエーター (bool)
                {
                    Config.Entry["LPC_Create"].Value = "false";
                }
                if (NeedsDefault("ATRAC3_Params")) // ATRAC3 引数 (string)
                {
                    Config.Entry["ATRAC3_Params"].Value = "at3tool -e -br 128 $InFile $OutFile";
                }
                if (NeedsDefault("ATRAC9_Params")) // ATRAC9 引数 (string)
                {
                    Config.Entry["ATRAC9_Params"].Value = "at9tool -e -br 168 -fs 48000 $InFile $OutFile";
                }
                if (NeedsDefault("Walkman_Params")) // Walkman 引数 (string)
                {
                    Config.Entry["Walkman_Params"].Value = "traconv --Convert --FileType OMA3 --BitRate -1 --Output $OutFile $InFile";
                }
                if (NeedsDefault("Walkman_EveryFmt")) // Walkman 常に形式固定
                {
                    Config.Entry["Walkman_EveryFmt"].Value = "false";
                }
                if (NeedsDefault("Walkman_Unattended")) // Walkman 無人（確認ダイアログを出さない）
                {
                    Config.Entry["Walkman_Unattended"].Value = "false";
                }
                if (NeedsDefault("Walkman_EveryFmt_OutputFmt")) // Walkman 出力フォーマット
                {
                    Config.Entry["Walkman_EveryFmt_OutputFmt"].Value = "1";
                }
                if (NeedsDefault("Walkman_EveryFmt_DecodeFmt")) // Walkman デコードフォーマット
                {
                    Config.Entry["Walkman_EveryFmt_DecodeFmt"].Value = "0";
                }
                if (NeedsDefault("Walkman_FixSongInformation")) // Walkman 楽曲情報固定
                {
                    Config.Entry["Walkman_FixSongInformation"].Value = "false";
                }
                if (NeedsDefault("Walkman_FileType")) // Walkman ファイル形式
                {
                    Config.Entry["Walkman_FileType"].Value = "OMA3";
                }
                if (NeedsDefault("Walkman_Bitrate")) // Walkman ビットレート
                {
                    Config.Entry["Walkman_Bitrate"].Value = "";
                }
                if (NeedsDefault("Walkman_Title")) // Walkman タイトル
                {
                    Config.Entry["Walkman_Title"].Value = "";
                }
                if (NeedsDefault("Walkman_SortTitle")) // Walkman SortTitle
                {
                    Config.Entry["Walkman_SortTitle"].Value = "";
                }
                if (NeedsDefault("Walkman_SubTitle")) // Walkman SubTitle
                {
                    Config.Entry["Walkman_SubTitle"].Value = "";
                }
                if (NeedsDefault("Walkman_SortSubTitle")) // Walkman SortSubTitle
                {
                    Config.Entry["Walkman_SortSubTitle"].Value = "";
                }
                if (NeedsDefault("Walkman_Artist")) // Walkman Artist
                {
                    Config.Entry["Walkman_Artist"].Value = "";
                }
                if (NeedsDefault("Walkman_SortArtist")) // Walkman SortArtist
                {
                    Config.Entry["Walkman_SortArtist"].Value = "";
                }
                if (NeedsDefault("Walkman_ArtistURL")) // Walkman ArtistURL
                {
                    Config.Entry["Walkman_ArtistURL"].Value = "";
                }
                if (NeedsDefault("Walkman_Album")) // Walkman Album
                {
                    Config.Entry["Walkman_Album"].Value = "";
                }
                if (NeedsDefault("Walkman_SortAlbum")) // Walkman SortAlbum
                {
                    Config.Entry["Walkman_SortAlbum"].Value = "";
                }
                if (NeedsDefault("Walkman_AlbumArtist")) // Walkman AlbumArtist
                {
                    Config.Entry["Walkman_AlbumArtist"].Value = "";
                }
                if (NeedsDefault("Walkman_SortAlbumArtist")) // Walkman SortAlbumArtist
                {
                    Config.Entry["Walkman_SortAlbumArtist"].Value = "";
                }
                if (NeedsDefault("Walkman_Genre")) // Walkman Genre
                {
                    Config.Entry["Walkman_Genre"].Value = "";
                }
                if (NeedsDefault("Walkman_Composer")) // Walkman Composer
                {
                    Config.Entry["Walkman_Composer"].Value = "";
                }
                if (NeedsDefault("Walkman_Lyricist")) // Walkman Lyricist
                {
                    Config.Entry["Walkman_Lyricist"].Value = "";
                }
                if (NeedsDefault("Walkman_TrackNumber")) // Walkman TrackNumber
                {
                    Config.Entry["Walkman_TrackNumber"].Value = "";
                }
                if (NeedsDefault("Walkman_TotalTracks")) // Walkman TotalTracks
                {
                    Config.Entry["Walkman_TotalTracks"].Value = "";
                }
                if (NeedsDefault("Walkman_Release")) // Walkman Release
                {
                    Config.Entry["Walkman_Release"].Value = "";
                }
                if (NeedsDefault("Walkman_Import")) // Walkman Import
                {
                    Config.Entry["Walkman_Import"].Value = "";
                }
                if (NeedsDefault("Walkman_Duration")) // Walkman Duration
                {
                    Config.Entry["Walkman_Duration"].Value = "";
                }
                if (NeedsDefault("Walkman_MilliSecond")) // Walkman MilliSecond
                {
                    Config.Entry["Walkman_MilliSecond"].Value = "";
                }
                if (NeedsDefault("Walkman_Lyrics")) // Walkman Lyrics
                {
                    Config.Entry["Walkman_Lyrics"].Value = "";
                }
                if (NeedsDefault("Walkman_LyricsMode")) // Walkman LyricsMode
                {
                    Config.Entry["Walkman_LyricsMode"].Value = "3";
                }
                if (NeedsDefault("Walkman_LinerNotes")) // Walkman LinerNotes
                {
                    Config.Entry["Walkman_LinerNotes"].Value = "";
                }
                if (NeedsDefault("Walkman_LinerNotesMode")) // Walkman LinerNotesMode
                {
                    Config.Entry["Walkman_LinerNotesMode"].Value = "3";
                }
                if (NeedsDefault("Walkman_Jacket")) // Walkman Jacket
                {
                    Config.Entry["Walkman_Jacket"].Value = "";
                }
                if (NeedsDefault("Walkman_JacketMode")) // Walkman JacketMode
                {
                    Config.Entry["Walkman_JacketMode"].Value = "3";
                }

                // 設定ダイアログ

                // General 項目
                if (NeedsDefault("Check_Update")) // アップデートを確認 (bool)
                {
                    Config.Entry["Check_Update"].Value = "true";
                }
                if (NeedsDefault("HideSplash")) // スプラッシュスクリーンを無効化 (bool)
                {
                    Config.Entry["HideSplash"].Value = "false";
                }
                if (NeedsDefault("ATRACEncodeSource")) // ATRACをエンコード用ソースとして読み込み (bool)
                {
                    Config.Entry["ATRACEncodeSource"].Value = "false";
                }
                if (NeedsDefault("SplashImage")) // スプラッシュスクリーン画像 (bool)
                {
                    Config.Entry["SplashImage"].Value = "false";
                }
                if (NeedsDefault("SplashImage_Path")) // スプラッシュスクリーン画像パス (string)
                {
                    Config.Entry["SplashImage_Path"].Value = "";
                }
                if (NeedsDefault("WindowDebug_BackgroundImage")) // WindowDebug 背景画像 (bool)
                {
                    Config.Entry["WindowDebug_BackgroundImage"].Value = "false";
                }
                if (NeedsDefault("WindowDebug_BackgroundImage_Path")) // WindowDebug 背景画像パス (string)
                {
                    Config.Entry["WindowDebug_BackgroundImage_Path"].Value = "";
                }
                if (NeedsDefault("Theme_FollowSystem")) // UIテーマをシステム設定に従う (bool)
                {
                    Config.Entry["Theme_FollowSystem"].Value = "true";
                }
                if (NeedsDefault("Theme_Mode")) // UIテーマ (string)
                {
                    Config.Entry["Theme_Mode"].Value = "Light";
                }

                // IO 項目
                if (NeedsDefault("Save_IsManual")) // ファイル保存方法 (bool)
                {
                    Config.Entry["Save_IsManual"].Value = "false";
                }
                if (NeedsDefault("Save_Isfolder")) // ファイル保存フォルダ (string)
                {
                    Config.Entry["Save_Isfolder"].Value = "";
                }
                if (NeedsDefault("Save_IsSubfolder")) // サブフォルダ作成 (bool)
                {
                    Config.Entry["Save_IsSubfolder"].Value = "false";
                }
                if (NeedsDefault("Save_Subfolder_Suffix")) // サブフォルダ接尾辞 (string)
                {
                    Config.Entry["Save_Subfolder_Suffix"].Value = "";
                }
                if (NeedsDefault("Save_NestFolderSource")) // ネスト方式のフォルダを読み込み、保存時にソースと同じネスト方式で保存 (bool)
                {
                    Config.Entry["Save_NestFolderSource"].Value = "false";
                }
                if (NeedsDefault("Save_DeleteHzSuffix")) // ファイル保存時、ファイル名の最後に追加されるHz表記を無効にする (bool)
                {
                    Config.Entry["Save_DeleteHzSuffix"].Value = "false";
                }
                if (NeedsDefault("ShowFolder")) // 変換後にフォルダを表示 (bool)
                {
                    Config.Entry["ShowFolder"].Value = "true";
                }

                // LPC 項目
                if (NeedsDefault("LPCPlaybackMethod")) // LPC 再生方法 (uint)
                {
                    Config.Entry["LPCPlaybackMethod"].Value = "0";
                }
                if (NeedsDefault("LPCUseASIODriver")) // LPC 使用するASIOドライバ (string)
                {
                    Config.Entry["LPCUseASIODriver"].Value = "";
                }
                if (NeedsDefault("LPCMultipleStreamAlwaysWASAPIorASIO")) // LPC マルチオーディオ再生時、常にWASAPIまたはASIO使用 (bool)
                {
                    Config.Entry["LPCMultipleStreamAlwaysWASAPIorASIO"].Value = "true";
                }
                if (NeedsDefault("LPCMultipleStreamPlaybackMethod")) // LPC マルチオーディオファイル再生方法 (uint)
                {
                    Config.Entry["LPCMultipleStreamPlaybackMethod"].Value = "0";
                }
                if (NeedsDefault("SmoothSamples")) // サンプル値の更新を滑らかにする (bool)
                {
                    Config.Entry["SmoothSamples"].Value = "true";
                }
                if (NeedsDefault("PlaybackATRAC")) // ATRAC読み込み時の再生インターフェースの有効 (bool)
                {
                    Config.Entry["PlaybackATRAC"].Value = "true";
                }
                if (NeedsDefault("PlaybackNus3Bank")) // NUS3BANK読み込み時の再生インターフェースの有効 (bool)
                {
                    Config.Entry["PlaybackNus3Bank"].Value = "true";
                }

                // Advanced 項目
                if (NeedsDefault("FasterATRAC")) // ATRAC即時変換 (bool)
                {
                    Config.Entry["FasterATRAC"].Value = "false";
                }
                if (NeedsDefault("FixedConvert")) // 形式固定 (bool)
                {
                    Config.Entry["FixedConvert"].Value = "false";
                }
                if (NeedsDefault("ConvertType")) // 形式固定有効化時の形式 (int)
                {
                    Config.Entry["ConvertType"].Value = "";
                }
                if (NeedsDefault("ForceConvertWaveOnly")) // waveファイルのみの読み込みでも変換を強制する (bool)
                {
                    Config.Entry["ForceConvertWaveOnly"].Value = "false";
                }

                if (NeedsDefault("DirectSoundBuffers")) // DirectSound使用時のバッファ (uint)
                {
                    Config.Entry["DirectSoundBuffers"].Value = "1";
                }
                if (NeedsDefault("DirectSoundBuffersValue")) // DirectSound使用時のバッファ値 (uint)
                {
                    Config.Entry["DirectSoundBuffersValue"].Value = "16";
                }
                if (NeedsDefault("DirectSoundLatency")) // DirectSound使用時のレイテンシ (uint)
                {
                    Config.Entry["DirectSoundLatency"].Value = "2";
                }
                if (NeedsDefault("DirectSoundLatencyValue")) // DirectSound使用時のレイテンシ値 (uint)
                {
                    Config.Entry["DirectSoundLatencyValue"].Value = "200";
                }
                if (NeedsDefault("WASAPILatencyShared")) // WASAPI(共有)使用時のレイテンシ (uint)
                {
                    Config.Entry["WASAPILatencyShared"].Value = "0";
                }
                if (NeedsDefault("WASAPILatencySharedValue")) // WASAPI(共有)使用時のレイテンシ値 (uint)
                {
                    Config.Entry["WASAPILatencySharedValue"].Value = "0";
                }
                if (NeedsDefault("WASAPILatencyExclusived")) // WASAPI(排他)使用時のレイテンシ (uint)
                {
                    Config.Entry["WASAPILatencyExclusived"].Value = "0";
                }
                if (NeedsDefault("WASAPILatencyExclusivedValue")) // WASAPI(排他)使用時のレイテンシ値 (uint)
                {
                    Config.Entry["WASAPILatencyExclusivedValue"].Value = "0";
                }

                if (NeedsDefault("Debugmode")) // デバッグモード (bool)
                {
                    Config.Entry["Debugmode"].Value = "false";
                }

                // New settings are added only when absent; retired keys are left intact.
                foreach (var entry in new (string Key, string Value)[] {
                    ("SkipPortablePlaylistConfirmation", "true"),
                    (PlaylistPlayback.DeviceKey, ""), (PlaylistPlayback.DeviceNameKey, ""), (PlaylistPlayback.RepeatKey, "false"),
                    (PlaylistSessionSettings.StartVolumeKey, "100"), (PlaylistSessionSettings.RememberVolumeKey, "false"),
                    (PlaylistSessionSettings.LastVolumeKey, ""), (PlaylistSessionSettings.RememberPlacementKey, "false"), (PlaylistSessionSettings.PlacementKey, ""),
                    (PlaylistPolicies.CacheKey, "0"), (PlaylistPolicies.ErrorKey, "Stop"), (PlaylistPolicies.DuplicateKey, "true"),
                    (PlaylistAppearance.EnabledKey, "false"), (PlaylistAppearance.PathKey, ""),
                    (AtracdencOptions.EnabledKey, "false"), (AtracdencOptions.ManualKey, "false"),
                    (AtracdencOptions.Key(AtracdencMode.Atrac1), ""),
                    (AtracdencOptions.Key(AtracdencMode.Atrac3Plus), ""),
                    (AtracdencOptions.Key(AtracdencMode.Decode), "") })
                    if (!Config.Entry.Exists(entry.Key))
                    {
                        Config.Entry[entry.Key].Value = entry.Value;
                        changed = true;
                    }

                // その他
                if (NeedsDefault("MiniDisc_Mode")) // MiniDisc SP/LP2/LP4 (int)
                {
                    Config.Entry["MiniDisc_Mode"].Value = ((int)MiniDiscMode.LP2).ToString(CultureInfo.InvariantCulture);
                }
                if (NeedsDefault("ToolStrip")) // メイン画面ToolStrip (int)
                {
                    Config.Entry["ToolStrip"].Value = "0";
                }

                FormMain.DebugInfo("[Config] Default value application completed.");
                return changed;
            }

            /// <summary>
            /// Config から bool を安全に取得する。キーがなかったり値が壊れていたら defaultValue。
            /// </summary>
            public static bool GetBool(string key, bool defaultValue = false)
            {
                try
                {
                    var raw = Config.Entry.Find(key)?.Value;
                    if (string.IsNullOrWhiteSpace(raw))
                        return defaultValue;

                    return bool.TryParse(raw, out var v) ? v : defaultValue;
                }
                catch
                {
                    return defaultValue;
                }
            }

            /// <summary>
            /// 階層キー版 (Config.Entry["Group","Key"] 用)
            /// </summary>
            public static bool GetBool(string[] keys, bool defaultValue = false)
            {
                try
                {
                    var raw = Config.Entry.Find(keys)?.Value;
                    if (string.IsNullOrWhiteSpace(raw))
                        return defaultValue;

                    return bool.TryParse(raw, out var v) ? v : defaultValue;
                }
                catch
                {
                    return defaultValue;
                }
            }

            /// <summary>
            /// Config から int を安全に取得する。
            /// </summary>
            public static int GetInt(string key, int defaultValue = 0)
            {
                try
                {
                    var raw = Config.Entry.Find(key)?.Value;
                    if (string.IsNullOrWhiteSpace(raw))
                        return defaultValue;

                    return int.TryParse(raw, out var v) ? v : defaultValue;
                }
                catch
                {
                    return defaultValue;
                }
            }

            public static int GetInt(string[] keys, int defaultValue = 0)
            {
                try
                {
                    var raw = Config.Entry.Find(keys)?.Value;
                    if (string.IsNullOrWhiteSpace(raw))
                        return defaultValue;

                    return int.TryParse(raw, out var v) ? v : defaultValue;
                }
                catch
                {
                    return defaultValue;
                }
            }

            /// <summary>
            /// Config から string を安全に取得する。空や null のときは defaultValue。
            /// </summary>
            public static string GetString(string key, string defaultValue = "")
            {
                try
                {
                    var raw = Config.Entry.Find(key)?.Value;
                    return string.IsNullOrWhiteSpace(raw) ? defaultValue : raw;
                }
                catch
                {
                    return defaultValue;
                }
            }

            public static string GetString(string[] keys, string defaultValue = "")
            {
                try
                {
                    var raw = Config.Entry.Find(keys)?.Value;
                    return string.IsNullOrWhiteSpace(raw) ? defaultValue : raw;
                }
                catch
                {
                    return defaultValue;
                }
            }
            private static string Q(string s)
            {
                // traconv へ渡す用：ダブルクォートはエスケープ
                return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
            }

            public static string QuoteArg(string value)
            {
                // traconv の引数として安全にクォート
                // " を \" にする（ProcessStartInfo.Arguments 前提の定番）
                value ??= "";
                value = value.Replace("\"", "\\\"");
                return $"\"{value}\"";
            }

            private static string BuildStrOpt(string key, string? value)
            {
                if (string.IsNullOrWhiteSpace(value)) return "";
                return " " + key + " " + Q(value.Trim());
            }

            public static string BuildStrOptQ(string optName, string? value)
            {
                value = value?.Trim() ?? "";
                if (value.Length == 0) return "";
                return $" {optName} {QuoteArg(value)}";
            }

            public static string BuildNumOpt(string optName, string? value, int min = int.MinValue, int max = int.MaxValue)
            {
                value = value?.Trim() ?? "";
                if (value.Length == 0) return "";

                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                    return ""; // 数値でないなら付与しない（ここは要件次第でエラー扱いも可）

                if (n < min || n > max)
                    return ""; // 範囲外は付与しない

                return $" {optName} \"{n}\"";
            }

            public sealed class SimpleTags
            {
                public string? Title;
                public string? Artist;
                public string? Album;
                public string? Genre;
                public string? TrackNumber;
                public string? TotalTracks;
            }

            /// <summary>
            /// ID3からタグ情報を取得
            /// </summary>
            /// <param name="path"></param>
            /// <param name="tags"></param>
            /// <returns></returns>
            public static bool TryReadId3v2Mp3(string path, out SimpleTags tags)
            {
                tags = new SimpleTags();

                try
                {
                    if (!File.Exists(path)) return false;
                    if (!path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) return false;

                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var br = new BinaryReader(fs);

                    // ID3 header: "ID3" + ver(2) + flags(1) + size(4 synchsafe)
                    var head = br.ReadBytes(10);
                    if (head.Length < 10) return false;
                    if (head[0] != (byte)'I' || head[1] != (byte)'D' || head[2] != (byte)'3') return false;

                    int tagSize =
                        ((head[6] & 0x7F) << 21) |
                        ((head[7] & 0x7F) << 14) |
                        ((head[8] & 0x7F) << 7) |
                        (head[9] & 0x7F);

                    if (tagSize <= 0) return false;

                    long tagEnd = 10L + tagSize;
                    while (fs.Position + 10 <= tagEnd)
                    {
                        byte[] frameHeader = br.ReadBytes(10);
                        if (frameHeader.Length < 10) break;

                        string id = Encoding.ASCII.GetString(frameHeader, 0, 4);
                        int size = (frameHeader[4] << 24) | (frameHeader[5] << 16) | (frameHeader[6] << 8) | frameHeader[7];
                        if (size <= 0 || fs.Position + size > tagEnd) { fs.Position = tagEnd; break; }

                        byte[] payload = br.ReadBytes(size);
                        if (payload.Length < 2) continue;

                        // テキストフレームは先頭1バイトが encoding
                        byte enc = payload[0];
                        string text = DecodeId3Text(enc, payload.AsSpan(1)).Trim('\0', ' ', '\r', '\n', '\t');

                        switch (id)
                        {
                            case "TIT2": tags.Title = text; break;
                            case "TPE1": tags.Artist = text; break;
                            case "TALB": tags.Album = text; break;
                            case "TCON": tags.Genre = text; break;
                            case "TRCK":
                                // "3/12" 形式あり
                                var parts = text.Split('/');
                                tags.TrackNumber = parts.Length >= 1 ? parts[0] : text;
                                tags.TotalTracks = parts.Length >= 2 ? parts[1] : tags.TotalTracks;
                                break;
                        }
                    }

                    return !(string.IsNullOrWhiteSpace(tags.Title) &&
                             string.IsNullOrWhiteSpace(tags.Artist) &&
                             string.IsNullOrWhiteSpace(tags.Album) &&
                             string.IsNullOrWhiteSpace(tags.Genre) &&
                             string.IsNullOrWhiteSpace(tags.TrackNumber));
                }
                catch
                {
                    return false;
                }
            }

            private static string DecodeId3Text(byte encoding, ReadOnlySpan<byte> data)
            {
                // 0: ISO-8859-1, 1: UTF-16 with BOM, 2: UTF-16BE, 3: UTF-8
                return encoding switch
                {
                    0 => Encoding.GetEncoding("ISO-8859-1").GetString(data),
                    1 => Encoding.Unicode.GetString(data),
                    2 => Encoding.BigEndianUnicode.GetString(data),
                    3 => Encoding.UTF8.GetString(data),
                    _ => Encoding.UTF8.GetString(data),
                };
            }

            public static bool TryReadTagsAny(string path, out SimpleTags tags)
            {
                tags = new SimpleTags();

                try
                {
                    if (!File.Exists(path)) return false;

                    using var f = TagLib.File.Create(path);
                    var t = f.Tag;
                    var performers = t.Performers ?? Array.Empty<string>();
                    var genres = t.Genres ?? Array.Empty<string>();

                    tags.Title = string.IsNullOrWhiteSpace(t.Title) ? null : t.Title;
                    tags.Artist = performers.Length > 0 ? performers[0] : null;
                    tags.Album = string.IsNullOrWhiteSpace(t.Album) ? null : t.Album;
                    tags.Genre = genres.Length > 0 ? genres[0] : null;

                    if (t.Track > 0) tags.TrackNumber = t.Track.ToString();
                    if (t.TrackCount > 0) tags.TotalTracks = t.TrackCount.ToString();
                    // 年（Release）は TagLib 側では Year
                    // 必要なら tags.Release = t.Year > 0 ? t.Year.ToString() : null;

                    return !(string.IsNullOrWhiteSpace(tags.Title) &&
                             string.IsNullOrWhiteSpace(tags.Artist) &&
                             string.IsNullOrWhiteSpace(tags.Album) &&
                             string.IsNullOrWhiteSpace(tags.Genre) &&
                             string.IsNullOrWhiteSpace(tags.TrackNumber));
                }
                catch
                {
                    return false;
                }
            }

            public static void PopulateWalkmanMetaFromOrigin(InputJob job)
            {
                job.Meta.Title = Path.GetFileNameWithoutExtension(job.OriginPath);
                try
                {
                    using var tfile = TagLib.File.Create(job.OriginPath);
                    TagLib.Tag tag = tfile.Tag;

                    job.Meta.Title = string.IsNullOrWhiteSpace(tag.Title)
                        ? Path.GetFileNameWithoutExtension(job.OriginPath)
                        : tag.Title;
                    job.Meta.SortTitle = tag.TitleSort ?? "";
                    job.Meta.Artist = tag.JoinedPerformers ?? "";
                    job.Meta.SortArtist = tag.JoinedPerformersSort ?? "";
                    job.Meta.Album = tag.Album ?? "";
                    job.Meta.SortAlbum = tag.AlbumSort ?? "";
                    job.Meta.AlbumArtist = tag.JoinedAlbumArtists ?? "";
                    job.Meta.SortAlbumArtist = string.Join("; ", tag.AlbumArtistsSort ?? Array.Empty<string>());
                    job.Meta.Genre = tag.JoinedGenres ?? "";
                    job.Meta.Composer = tag.JoinedComposers ?? "";
                    job.Meta.TrackNumber = (tfile.Tag.Track != 0) ? tfile.Tag.Track.ToString() : "";
                    job.Meta.TotalTracks = (tfile.Tag.TrackCount != 0) ? tfile.Tag.TrackCount.ToString() : "";
                    job.Meta.ReleaseYear = (tfile.Tag.Year != 0) ? tfile.Tag.Year.ToString() : "";

                    // ★ジャケット抽出（既に手動指定されているなら上書きしない方が安全）
                    if (string.IsNullOrWhiteSpace(job.Meta.JacketPath))
                    {
                        string tempJacketDir = Path.Combine(Directory.GetCurrentDirectory(), "_temp", "jacket");
                        string? jacket = WalkmanJacketExtractor.TryExtractEmbeddedJacketToTemp(job.OriginPath, tempJacketDir, job.Index);
                        if (!string.IsNullOrWhiteSpace(jacket))
                        {
                            job.Meta.JacketPath = jacket;
                            // An extracted file is an explicit picture source.  Leaving the
                            // default "Auto" here makes TraConv decide how to interpret it and
                            // can result in the jacket not being written when the metadata form
                            // is shown.  Keep attended and unattended conversion identical.
                            job.Meta.JacketMode = "Picture";
                        }
                    }
                }
                catch
                {
                    // タグ取得不可は空のまま（WAV/未知形式/破損など）
                }
            }

            public static string BuildTraConvMetaArgs(Common.WalkmanMeta meta)
            {
                var sb = new StringBuilder();

                sb.Append(BuildStrOptQ("--Title", meta.Title));
                sb.Append(BuildStrOptQ("--Artist", meta.Artist));
                sb.Append(BuildStrOptQ("--Album", meta.Album));
                sb.Append(BuildStrOptQ("--Genre", meta.Genre));

                // TrackNumber は 1～9999 程度に制限（必要なら変更）
                sb.Append(BuildNumOpt("--TrackNumber", meta.TrackNumber, 1, 9999));

                // ReleaseYear は年（1～9999）
                sb.Append(BuildNumOpt("--Release", meta.ReleaseYear, 1, 9999));

                return sb.ToString();
            }

            public static int NormalizeWalkmanOutputFormatIndex(int index)
            {
                return index is >= 0 and <= 8 ? index : 1;
            }

            public static bool IsWalkmanDrmProtectedOutputFormat(int index)
            {
                return NormalizeWalkmanOutputFormatIndex(index) is 2 or 4 or 6 or 8;
            }

            public static string GetWalkmanFileType(int index)
            {
                return NormalizeWalkmanOutputFormatIndex(index) switch
                {
                    0 => "PCM",
                    1 => "OMA3",
                    2 => "OMG3",
                    3 => "AAL3",
                    4 => "KDR3",
                    5 => "OMAP",
                    6 => "OMGP",
                    7 => "AALP",
                    8 => "KDRP",
                    _ => "OMA3",
                };
            }

            public static string GetWalkmanExtension(int index)
            {
                return NormalizeWalkmanOutputFormatIndex(index) switch
                {
                    2 or 6 => ".omg",
                    4 or 8 => ".kdr",
                    _ => ".oma",
                };
            }

            public static string GetWalkmanSaveFilter(int index)
            {
                return NormalizeWalkmanOutputFormatIndex(index) switch
                {
                    0 => "PCM ATRAC (*.oma)|*.oma;",
                    1 => "OpenMG ATRAC3 (*.oma)|*.oma;",
                    2 => "OpenMG ATRAC3 (*.omg)|*.omg;",
                    3 => "ATRAC3 Advanced Lossless (*.oma)|*.oma;",
                    4 => "ATRAC3 Video Clip (*.kdr)|*.kdr;",
                    5 => "OpenMG ATRAC3+ (*.oma)|*.oma;",
                    6 => "OpenMG ATRAC3+ (*.omg)|*.omg;",
                    7 => "ATRAC3+ Advanced Lossless (*.oma)|*.oma;",
                    8 => "ATRAC3+ Video Clip (*.kdr)|*.kdr;",
                    _ => "OpenMG ATRAC3 (*.oma)|*.oma;",
                };
            }

            public static void ApplyConfiguredWalkmanMeta(InputJob job)
            {
                if (job == null) throw new ArgumentNullException(nameof(job));

                WalkmanMeta meta = job.Meta;
                meta.Title = GetConfigValueAllowEmpty("Walkman_Title");
                meta.SortTitle = GetConfigValueAllowEmpty("Walkman_SortTitle");
                meta.Subtitle = GetConfigValueAllowEmpty("Walkman_SubTitle");
                meta.SortSubtitle = GetConfigValueAllowEmpty("Walkman_SortSubTitle");
                meta.Artist = GetConfigValueAllowEmpty("Walkman_Artist");
                meta.SortArtist = GetConfigValueAllowEmpty("Walkman_SortArtist");
                meta.ArtistUrl = GetConfigValueAllowEmpty("Walkman_ArtistURL");
                meta.Album = GetConfigValueAllowEmpty("Walkman_Album");
                meta.SortAlbum = GetConfigValueAllowEmpty("Walkman_SortAlbum");
                meta.AlbumArtist = GetConfigValueAllowEmpty("Walkman_AlbumArtist");
                meta.SortAlbumArtist = GetConfigValueAllowEmpty("Walkman_SortAlbumArtist");
                meta.Genre = GetConfigValueAllowEmpty("Walkman_Genre");
                meta.Composer = GetConfigValueAllowEmpty("Walkman_Composer");
                meta.Lyricist = GetConfigValueAllowEmpty("Walkman_Lyricist");
                meta.TrackNumber = GetConfigValueAllowEmpty("Walkman_TrackNumber");
                meta.TotalTracks = GetConfigValueAllowEmpty("Walkman_TotalTracks");
                meta.ReleaseYear = GetConfigValueAllowEmpty("Walkman_Release");
                meta.Import = GetConfigValueAllowEmpty("Walkman_Import");
                meta.Duration = GetConfigValueAllowEmpty("Walkman_Duration");
                meta.MilliSecond = GetConfigValueAllowEmpty("Walkman_MilliSecond");
                meta.LyricsPath = GetConfiguredWalkmanPath("Walkman_Lyrics", "--Lyrics");
                meta.LyricsMode = GetWalkmanContentMode(GetInt("Walkman_LyricsMode", 3));
                meta.LinerNotesPath = GetConfiguredWalkmanPath("Walkman_LinerNotes", "--LinerNotes");
                meta.LinerNotesMode = GetWalkmanContentMode(GetInt("Walkman_LinerNotesMode", 3));
                meta.JacketPath = GetConfiguredWalkmanPath("Walkman_Jacket", "--Jacket");
                meta.JacketMode = GetWalkmanContentMode(GetInt("Walkman_JacketMode", 3), allowHybrid: false);
                meta.FileType = GetWalkmanFileType(GetInt("Walkman_EveryFmt_OutputFmt", 1));
            }

            private static string GetConfigValueAllowEmpty(string key)
            {
                try
                {
                    return Config.Entry.Exists(key) ? Config.Entry[key].Value ?? "" : "";
                }
                catch
                {
                    return "";
                }
            }

            private static string GetConfiguredWalkmanPath(string key, string optionName)
            {
                string value = GetConfigValueAllowEmpty(key).Trim();
                if (value.StartsWith(optionName, StringComparison.OrdinalIgnoreCase))
                    value = value[optionName.Length..].Trim();

                if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                    value = value[1..^1];

                return value.Replace("\\\"", "\"");
            }

            public static string GetWalkmanContentMode(int index, bool allowHybrid = true)
            {
                return index switch
                {
                    0 => "Delete",
                    1 => "Text",
                    2 => "Picture",
                    4 when allowHybrid => "Hybrid",
                    _ => "Auto",
                };
            }

            public static string BuildTraConvArgsForJob(InputJob job, string inFile, string outFile)
            {
                if (job == null) throw new ArgumentNullException(nameof(job));
                if (job.Meta == null) throw new InvalidOperationException("job.Meta is null.");
                if (string.IsNullOrWhiteSpace(inFile)) throw new ArgumentException("inFile is empty.", nameof(inFile));
                if (string.IsNullOrWhiteSpace(outFile)) throw new ArgumentException("outFile is empty.", nameof(outFile));

                var meta = job.Meta;

                // ★FileType 必須（未指定＝PCM16化＆タグ無しになり得る）
                string fileType = meta.FileType?.Trim() ?? "";
                if (fileType.Length == 0)
                {
                    // 既存の設定キー名に合わせてください（例）
                    fileType = Utils.GetString("Walkman_FileType", "").Trim();
                }
                if (fileType.Length == 0)
                {
                    throw new InvalidOperationException("Walkman FileType is required. Set job.Meta.FileType (or config Walkman_FileType).");
                }

                // Bitrate は既存運用（未指定なら -1）
                string bitrate = Utils.GetString("Walkman_Bitrate", "-1").Trim();
                if (bitrate.Length == 0) bitrate = "-1";

                // Import は任意（未指定なら今日）
                string import = Utils.GetString("Walkman_Import", DateTime.Now.ToString("yyyy/MM/dd")).Trim();

                var sb = new StringBuilder();
                sb.Append("--Convert");

                sb.Append(BuildStrOpt("--FileType", fileType));
                sb.Append(" --Bitrate ").Append(bitrate);

                sb.Append(BuildStrOpt("--Title", meta.Title));
                sb.Append(BuildStrOpt("--SortTitle", meta.SortTitle));
                sb.Append(BuildStrOpt("--Subtitle", meta.Subtitle));
                sb.Append(BuildStrOpt("--SortSubtitle", meta.SortSubtitle));
                sb.Append(BuildStrOpt("--Artist", meta.Artist));
                sb.Append(BuildStrOpt("--SortArtist", meta.SortArtist));
                sb.Append(BuildStrOpt("--ArtistURL", meta.ArtistUrl));
                sb.Append(BuildStrOpt("--Album", meta.Album));
                sb.Append(BuildStrOpt("--SortAlbum", meta.SortAlbum));
                sb.Append(BuildStrOpt("--AlbumArtist", meta.AlbumArtist));
                sb.Append(BuildStrOpt("--SortAlbumArtist", meta.SortAlbumArtist));
                sb.Append(BuildStrOpt("--Genre", meta.Genre));
                sb.Append(BuildStrOpt("--Composer", meta.Composer));
                sb.Append(BuildStrOpt("--Lyricist", meta.Lyricist));

                // 数値化しない：空なら出さない
                sb.Append(BuildStrOpt("--TrackNumber", meta.TrackNumber));
                sb.Append(BuildStrOpt("--TotalTracks", meta.TotalTracks));

                // Release は年文字列（あなたのMeta設計通り）
                sb.Append(BuildStrOpt("--Release", meta.ReleaseYear));

                sb.Append(BuildStrOpt("--Import", string.IsNullOrWhiteSpace(meta.Import) ? import : meta.Import));
                sb.Append(BuildStrOpt("--Duration", meta.Duration));
                sb.Append(BuildStrOpt("--MilliSecond", meta.MilliSecond));

                string jacketPath = meta.JacketPath?.Trim() ?? "";
                string jacketMode = string.IsNullOrWhiteSpace(meta.JacketMode)
                    ? "Auto"
                    : meta.JacketMode.Trim();

                if (jacketPath.Length > 0 && !File.Exists(jacketPath))
                    throw new FileNotFoundException("The jacket image file cannot be found.", jacketPath);

                if (jacketPath.Length == 0 && jacketMode.Equals("Picture", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("A jacket image path is required when Jacket Mode is Picture.");

                if (jacketPath.Length > 0)
                {
                    sb.Append(BuildStrOpt("--Jacket", jacketPath));
                    if (jacketMode.Equals("Auto", StringComparison.OrdinalIgnoreCase))
                        jacketMode = "Picture";
                    sb.Append(" --JacketMode ").Append(jacketMode);
                }
                else
                {
                    sb.Append(" --JacketMode ").Append(jacketMode);
                }

                if (!string.IsNullOrWhiteSpace(meta.LyricsPath))
                {
                    sb.Append(BuildStrOpt("--Lyrics", meta.LyricsPath));
                    if (!string.IsNullOrWhiteSpace(meta.LyricsMode))
                        sb.Append(" --LyricsMode ").Append(meta.LyricsMode.Trim());
                    else
                        sb.Append(" --LyricsMode Auto");
                }
                else
                {
                    sb.Append(" --LyricsMode Auto");
                }

                if (!string.IsNullOrWhiteSpace(meta.LinerNotesPath))
                {
                    sb.Append(BuildStrOpt("--LinerNotes", meta.LinerNotesPath));
                    if (!string.IsNullOrWhiteSpace(meta.LinerNotesMode))
                        sb.Append(" --LinerNotesMode ").Append(meta.LinerNotesMode.Trim());
                    else
                        sb.Append(" --LinerNotesMode Auto");
                }
                else
                {
                    sb.Append(" --LinerNotesMode Auto");
                }

                // 既存踏襲（必要なら）
                //sb.Append(" --LyricsMode Auto --LinerNotesMode Auto");

                // 入出力（※RunAtracToolWithValidation に任せるなら $InFile/$OutFile でもよい）
                sb.Append(" --Output ").Append(QuoteArg(outFile)).Append(' ').Append(QuoteArg(inFile));

                return sb.ToString();
            }
            // 既に同等があるならそれを使ってOK
            private static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";


        }

        public static class WalkmanJacketExtractor
        {
            public static string? TryExtractEmbeddedJacketToTemp(string originPath, string tempDir, int index = 0)
            {
                if (string.IsNullOrWhiteSpace(originPath) || !System.IO.File.Exists(originPath))
                {
                    FormMain.DebugWarn($"[WalkmanJacket] Extraction skipped: source not found. path={originPath}");
                    return null;
                }

                Directory.CreateDirectory(tempDir);

                try
                {
                    FormMain.DebugInfo($"[WalkmanJacket] Extraction started. source={originPath}");
                    // ★ 明示的に TagLib.File
                    using var tf = TagLib.File.Create(originPath);

                    var pics = tf.Tag.Pictures;
                    if (pics == null || pics.Length == 0)
                    {
                        FormMain.DebugInfo($"[WalkmanJacket] No embedded jacket. source={originPath}");
                        return null;
                    }

                    var pic =
                        pics.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover)
                        ?? pics[0];

                    if (pic?.Data == null || pic.Data.Count == 0)
                    {
                        FormMain.DebugWarn($"[WalkmanJacket] Embedded jacket has no data. source={originPath}");
                        return null;
                    }

                    string ext = MimeToExtension(pic.MimeType);
                    if (string.IsNullOrEmpty(ext))
                        ext = GuessExtensionFromHeader(pic.Data.Data) ?? ".jpg";

                    string baseName = Path.GetFileNameWithoutExtension(originPath);
                    string hash = ShortHash(originPath + "|" + index);

                    string outPath = Path.Combine(tempDir, $"{baseName}__jkt_{hash}{ext}");

                    // ★ 明示的に System.IO.File
                    //System.IO.File.WriteAllBytes(outPath, pic.Data.Data);

                    //return outPath;

                    System.IO.File.WriteAllBytes(outPath, pic.Data.Data);

                    // ★traconv 向けに正規化して返す
                    var normalized = NormalizeJacketForTraConv(outPath, maxSize: 600);
                    if (!string.IsNullOrWhiteSpace(normalized) && !string.Equals(normalized, outPath, StringComparison.OrdinalIgnoreCase))
                    {
                        // 最適化前を削除（残す必要なし）
                        try { System.IO.File.Delete(outPath); } catch { /* 無視 */ }
                        FormMain.DebugInfo($"[WalkmanJacket] Extraction completed. output={normalized}");
                        return normalized;
                    }

                    FormMain.DebugInfo($"[WalkmanJacket] Extraction completed. output={outPath}");
                    return outPath;
                }
                catch (Exception ex)
                {
                    FormMain.DebugWarn($"[WalkmanJacket] Extraction failed. source={originPath}, error={ex.Message}");
                    return null;
                }
            }

            private static string MimeToExtension(string? mime)
            {
                mime = (mime ?? "").ToLowerInvariant();
                return mime switch
                {
                    "image/jpeg" or "image/jpg" => ".jpg",
                    "image/png" => ".png",
                    "image/gif" => ".gif",
                    "image/bmp" => ".bmp",
                    "image/webp" => ".webp",
                    _ => ""
                };
            }

            private static string? GuessExtensionFromHeader(byte[] data)
            {
                if (data.Length >= 8 &&
                    data[0] == 0x89 && data[1] == 0x50 &&
                    data[2] == 0x4E && data[3] == 0x47)
                    return ".png";

                if (data.Length >= 3 &&
                    data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
                    return ".jpg";

                return null;
            }

            private static string ShortHash(string s)
            {
                var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(s));
                return BitConverter.ToString(bytes, 0, 8).Replace("-", "").ToLowerInvariant();
            }

            public static string? NormalizeJacketForTraConv(string srcPath, int maxSize = 600)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(srcPath) || !System.IO.File.Exists(srcPath))
                        return null;

                    // traconv 安定化のため、常に JPG に寄せる（PNG透明などが必要なら PNG にしてもOK）
                    string dir = Path.GetDirectoryName(srcPath)!;
                    string name = Path.GetFileNameWithoutExtension(srcPath);
                    string outPath = Path.Combine(dir, $"{name}__traconv.jpg");

                    using var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var img = Image.FromStream(fs);

                    int w = img.Width;
                    int h = img.Height;

                    // リサイズ判定
                    double scale = 1.0;
                    if (w > maxSize || h > maxSize)
                    {
                        scale = Math.Min((double)maxSize / w, (double)maxSize / h);
                    }

                    int nw = Math.Max(1, (int)Math.Round(w * scale));
                    int nh = Math.Max(1, (int)Math.Round(h * scale));

                    using var bmp = new Bitmap(nw, nh);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.DrawImage(img, 0, 0, nw, nh);
                    }

                    // JPG（品質 90）
                    var enc = ImageCodecInfo.GetImageEncoders().FirstOrDefault(e => e.MimeType?.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase) == true);
                    if (enc is null)
                    {
                        FormMain.DebugWarn("[WalkmanJacket] JPEG encoder not found.");
                        return null;
                    }

                    using var ep = new EncoderParameters(1);
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);

                    bmp.Save(outPath, enc, ep);

                    if (!System.IO.File.Exists(outPath))
                    {
                        FormMain.DebugWarn($"[WalkmanJacket] Normalized file was not created. output={outPath}");
                        return null;
                    }

                    FormMain.DebugInfo($"[WalkmanJacket] Normalized jacket. source={srcPath}, output={outPath}, size={nw}x{nh}");
                    return outPath;
                }
                catch (Exception ex)
                {
                    FormMain.DebugWarn($"[WalkmanJacket] Normalize failed. source={srcPath}, error={ex.Message}");
                    return null;
                }
            }
        }

        public static class WpfWindowRegistry
        {
            private static readonly HashSet<WeakReference<System.Windows.Window>> _windows = new();

            public static void Register(System.Windows.Window w)
            {
                Cleanup();
                _windows.Add(new WeakReference<System.Windows.Window>(w));
                w.Closed += (_, __) => Cleanup();
            }

            public static IReadOnlyList<System.Windows.Window> Windows
            {
                get
                {
                    Cleanup();
                    return _windows
                        .Select(r => r.TryGetTarget(out var w) ? w : null)
                        .Where(w => w != null)
                        .ToList()!;
                }
            }

            public static T? Find<T>() where T : System.Windows.Window
                => Windows.OfType<T>().FirstOrDefault();

            private static void Cleanup()
                => _windows.RemoveWhere(r => !r.TryGetTarget(out _));
        }

        /// <summary>
        /// ネットワーク系関数
        /// </summary>
        internal class Network
        {
            /// <summary>
            /// 文字列をURIに変換
            /// </summary>
            /// <param name="uri">URI文字列</param>
            /// <returns></returns>
            public static Uri GetUri(string uri)
            {
                return new Uri(uri);
            }

            public static Stream GetWebStream(HttpClient httpClient, Uri uri)
            {
                FormMain.DebugInfo($"[Network] Get stream started. uri={uri}");
                Stream stream = httpClient.GetStreamAsync(uri).Result;
                FormMain.DebugInfo($"[Network] Get stream completed. uri={uri}");
                return stream;
            }

            public static async Task<Stream> GetWebStreamAsync(HttpClient httpClient, Uri uri)
            {
                FormMain.DebugInfo($"[Network] Get stream started. uri={uri}");
                Stream stream = await httpClient.GetStreamAsync(uri);
                FormMain.DebugInfo($"[Network] Get stream completed. uri={uri}");
                return stream;
            }

            public static async Task<Image> GetWebImageAsync(HttpClient httpClient, Uri uri)
            {
                FormMain.DebugInfo($"[Network] Get image started. uri={uri}");
                using Stream stream = await GetWebStreamAsync(httpClient, uri);
                using Image source = Image.FromStream(stream);
                Image image = new Bitmap(source);
                FormMain.DebugInfo($"[Network] Get image completed. uri={uri}");
                return image;
            }
        }

        public class Config
        {
            private static readonly XmlSerializer Serializer = new(typeof(ConfigEntry));
            private sealed record LoadedConfig(string Path, byte[] Xml, ConfigEntry Snapshot);
            private static volatile LoadedConfig? lastLoad;
            private const int MaxCachedBytes = 256 * 1024;
            /// <summary>
            /// ルートエントリ
            /// </summary>
            public static ConfigEntry Entry = new() { Key = "ConfigRoot" };
            public static void Reset()
            {
                Entry = new ConfigEntry() { Key = "ConfigRoot" };
                FormMain.DebugInfo("[Config] Config entry reset.");
            }
            public static void Load(string filename)
            {
                if (!File.Exists(filename))
                {
                    FormMain.DebugWarn($"[Config] Load skipped: not found. path={filename}");
                    return;
                }
                FormMain.DebugInfo($"[Config] Load started. path={filename}");
                string path = Path.GetFullPath(filename);
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (file.Length <= MaxCachedBytes)
                {
                    var loaded = lastLoad;
                    if (loaded != null && string.Equals(loaded.Path, path, StringComparison.OrdinalIgnoreCase) &&
                        HasSameContents(file, loaded.Xml))
                    {
                        // Explicit reload still rolls back unsaved edits.
                        if (!loaded.Snapshot.HasSameSettings(Entry)) Entry = loaded.Snapshot.Clone();
                        return;
                    }
                    file.Position = 0;
                    byte[] xml = new byte[(int)file.Length];
                    file.ReadExactly(xml);
                    using var memory = new MemoryStream(xml, writable: false);
                    var root = Deserialize(memory);
                    lastLoad = new(path, xml, root.Clone());
                    Entry = root;
                }
                else
                {
                    Entry = Deserialize(file);
                    lastLoad = null;
                }
                FormMain.DebugInfo($"[Config] Load completed. path={filename}");
            }

            private static ConfigEntry Deserialize(Stream stream)
            {
                using var streamReader = new StreamReader(stream, Encoding.UTF8);
                using var xmlReader = XmlReader.Create(streamReader, new XmlReaderSettings() { CheckCharacters = false });
                return (ConfigEntry)Serializer.Deserialize(xmlReader)!;
            }
            public static void Save(string filename)
            {
                FormMain.DebugInfo($"[Config] Save started. path={filename}");
                var loaded = lastLoad;
                if (loaded != null && string.Equals(loaded.Path, Path.GetFullPath(filename), StringComparison.OrdinalIgnoreCase) &&
                    loaded.Snapshot.HasSameSettings(Entry) && HasSameContents(filename, loaded.Xml))
                    return;
                using var xml = new MemoryStream();
                using (var writer = new StreamWriter(xml, Encoding.UTF8, 4096, leaveOpen: true))
                    Serializer.Serialize(writer, Entry);
                var bytes = xml.GetBuffer().AsSpan(0, checked((int)xml.Length));
                if (HasSameContents(filename, bytes))
                {
                    FormMain.DebugInfo($"[Config] Save skipped: unchanged. path={filename}");
                    return;
                }
                string tempFilename = filename + ".tmp-" + Guid.NewGuid().ToString("N");
                try
                {
                    using (var fileStream = new FileStream(
                        tempFilename,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None,
                        4096,
                        FileOptions.WriteThrough))
                    {
                        fileStream.Write(bytes);
                        fileStream.Flush(flushToDisk: true);
                    }

                    File.Move(tempFilename, filename, overwrite: true);
                    FormMain.DebugInfo($"[Config] Save completed. path={filename}");
                }
                finally
                {
                    try
                    {
                        if (File.Exists(tempFilename))
                            File.Delete(tempFilename);
                    }
                    catch (Exception ex)
                    {
                        FormMain.DebugWarn($"[Config] Failed to remove temporary config file. path={tempFilename}, error={ex.Message}");
                    }
                }
            }

            private static bool HasSameContents(string filename, ReadOnlySpan<byte> bytes)
            {
                try
                {
                    using var file = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    return HasSameContents(file, bytes);
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }

            private static bool HasSameContents(FileStream file, ReadOnlySpan<byte> bytes)
            {
                if (file.Length != bytes.Length) return false;
                Span<byte> buffer = stackalloc byte[4096];
                while (!bytes.IsEmpty)
                {
                    int count = file.Read(buffer[..Math.Min(buffer.Length, bytes.Length)]);
                    if (count == 0 || !buffer[..count].SequenceEqual(bytes[..count])) return false;
                    bytes = bytes[count..];
                }
                return true;
            }
        }

        /// <summary>
        /// ConfigEntryクラス。設定の1レコード
        /// </summary>
        public class ConfigEntry
        {
            /// <summary>
            /// 設定レコードののキー
            /// </summary>
            public string Key { get; set; } = null!;
            /// <summary>
            /// 設定レコードの値
            /// </summary>
            public string Value { get; set; } = null!;
            /// <summary>
            /// 子アイテム
            /// </summary>
            public List<ConfigEntry>? Children { get; set; }
            /// <summary>
            /// キーを指定して子アイテムからConfigEntryを取得します。
            /// </summary>
            /// <param name="key"></param>
            /// <returns></returns>
            public ConfigEntry Get(string key)
            {
                var entry = Find(key);
                if (entry == null)
                {
                    if (Children == null)
                        Children = new List<ConfigEntry>();
                    entry = new ConfigEntry() { Key = key };
                    Children.Add(entry);
                }
                return entry;
            }
            /// <summary>
            /// 子アイテムにConfigEntryを追加します。
            /// </summary>
            /// <param name="key">キー</param>
            /// <param name="o">設定値</param>
            public void Add(string key, string? o)
            {
                ConfigEntry? entry = Find(key);
                if (entry != null)
                    entry.Value = o!;
                else
                {
                    if (Children == null)
                        Children = new List<ConfigEntry>();
                    entry = new ConfigEntry() { Key = key, Value = o! };
                    Children.Add(entry);
                }
            }
            /// <summary>
            /// 子アイテムからConfigEntryを取得します。存在しなければ新しいConfigEntryが作成されます。
            /// </summary>
            /// <param name="key">キー</param>
            /// <returns></returns>
            public ConfigEntry this[string key]
            {
                set => Add(key, null);
                get => Get(key);
            }
            /// <summary>
            /// 子アイテムからConfigEntryを取得します。存在しなければ新しいConfigEntryが作成されます。
            /// </summary>
            /// <param name="keys">キー、カンマで区切って階層指定します</param>
            /// <returns></returns>
            public ConfigEntry this[params string[] keys]
            {
                set
                {
                    ConfigEntry entry = this;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        entry = entry[keys[i]];
                    }
                }
                get
                {
                    ConfigEntry entry = this;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        entry = entry[keys[i]];
                    }
                    return entry;
                }
            }

            /// <summary>
            /// 指定したキーが子アイテムに存在するか調べます。再帰的調査はされません。
            /// </summary>
            /// <param name="key">キー</param>
            /// <returns>キーが存在すればTrue</returns>
            public bool Exists(string key) => Find(key) != null;

            internal ConfigEntry? Find(string key)
            {
                if (Children != null)
                    foreach (var child in Children)
                        if (child.Key == key) return child;
                return null;
            }

            internal bool HasSameSettings(ConfigEntry other)
            {
                int count = Children?.Count ?? 0;
                if (Key != other.Key || Value != other.Value || count != (other.Children?.Count ?? 0)) return false;
                for (int i = 0; i < count; i++)
                    if (!Children![i].HasSameSettings(other.Children![i])) return false;
                return true;
            }

            internal ConfigEntry Clone() => new()
            {
                Key = Key,
                Value = Value,
                Children = Children?.ConvertAll(child => child.Clone())
            };

            internal ConfigEntry? Find(string[] keys)
            {
                ConfigEntry? entry = this;
                foreach (string key in keys)
                {
                    entry = entry.Find(key);
                    if (entry == null) break;
                }
                return entry;
            }
            /// <summary>
            /// 指定したキーが子アイテムに存在するか調べます。階層をまたいだ指定をします。
            /// </summary>
            /// <param name="keys">キー、カンマで区切って階層指定します。</param>
            /// <returns>キーが存在すればTrue</returns>
            public bool Exists(params string[] keys)
            {
                return Find(keys) != null;
            }
        }

    }
}
