using System.IO;
using ATRACTool_Reloaded.Localizable;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

public partial class FormMain
{
    private const string WaveOutputFilters =
        "AAC (*.m4a)|*.m4a|AAC (*.aac)|*.aac|AIFF (*.aiff, *.aif)|*.aiff;*.aif|" +
        "Apple Lossless (*.alac)|*.alac|FLAC (*.flac)|*.flac|MP3 (*.mp3)|*.mp3|" +
        "Vorbis (*.ogg)|*.ogg|PCM WAV (*.wav)|*.wav";

    private static string WaveInputFilters()
    {
        string[] parts = AddDsdOpenFilter(Localization.ConverterFilters).Split('|');
        parts[^1] += ";*.oma;*.omg;*.aif";
        return string.Join("|", parts) + "|Walkman / OpenMG (*.oma, *.omg)|*.oma;*.omg";
    }

    private void AudioToWAVEToolStripMenuItem_Click(object sender, EventArgs e) => ConvertFromTools(toWave: true);
    private void WAVEToAudioToolStripMenuItem_Click(object sender, EventArgs e) => ConvertFromTools(toWave: false);

    private bool SelectWaveTarget(bool fixedConvert)
    {
        if (fixedConvert)
        {
            Generic.WTAmethod = (Constants.WTAType)Utils.GetInt("ConvertType");
            return true;
        }
        var dialog = new WindowATWSelectTarget();
        WpfWindowRegistry.Register(dialog);
        return dialog.ShowDialog() == true;
    }

    private void ConvertFromTools(bool toWave)
    {
        using var open = new OpenFileDialog
        {
            Filter = toWave ? WaveInputFilters() : Localization.WAVEFilter,
            Title = Localization.OpenDialogTitle,
            Multiselect = true,
            RestoreDirectory = true
        };
        if (toWave) open.FilterIndex = open.Filter.Split('|').Length / 2 - 1;
        if (open.ShowDialog(this) != DialogResult.OK) return;
        string[] inputs = open.FileNames;
        if (toWave && !SelectWaveTarget(Utils.GetBool("FixedConvert"))) return;
        int? rate = toWave ? AudioConversionBatch.SampleRate(Generic.WTAmethod) : null;
        try
        {
            AudioConversionBatch batch;
            string destination;
            if (inputs.Length == 1)
            {
                using var save = new SaveFileDialog
                {
                    FileName = Utils.SFDRandomNumber(),
                    Filter = toWave ? Localization.WAVEFilter : WaveOutputFilters,
                    FilterIndex = toWave ? 1 : WaveOutputFilters.Split('|').Length / 2,
                    Title = Localization.SaveDialogTitle,
                    OverwritePrompt = true,
                    RestoreDirectory = true
                };
                if (save.ShowDialog(this) != DialogResult.OK) return;
                destination = save.FileName;
                batch = AudioConversionBatch.Single(inputs[0], destination, rate);
            }
            else
            {
                using var folder = new FolderBrowserDialog
                {
                    Description = Localization.FolderSaveDialogTitle,
                    RootFolder = Environment.SpecialFolder.MyDocuments
                };
                if (folder.ShowDialog(this) != DialogResult.OK) return;
                destination = folder.SelectedPath;
                if (!toWave)
                {
                    var format = new WindowATWSelect();
                    WpfWindowRegistry.Register(format);
                    if (format.ShowDialog() != true) return;
                    Utils.SetWTAFormat(Generic.WTAFlag);
                }
                batch = AudioConversionBatch.ForFolder(inputs, destination, toWave ? ".wav" : Generic.WTAFmt, rate);
                int collisions = batch.Items.Count(item => item.Overwrite);
                if (collisions > 0)
                {
                    string warning = PlaylistPlayback.Text(
                        $"同名の出力ファイル {collisions} 件を上書きしますか？",
                        $"Overwrite {collisions} existing output file(s)?",
                        $"是否覆盖 {collisions} 个同名输出文件？");
                    if (MessageBox.Show(this, warning, Localization.MSGBoxWarningCaption, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                }
            }

            if (!RunAudioBatch(batch, toWave)) return;
            MessageBox.Show(this, Localization.ConvertSuccessCaption, Localization.MSGBoxSuccessCaption,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Utils.ShowFolder(destination, Utils.GetBool("ShowFolder", true));
            ResetStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowConversionError(ex);
        }
    }

    private bool RunAudioBatch(AudioConversionBatch batch, bool toWave)
    {
        using var progress = new FormProgress(batch.Run);
        Generic.ProgressMax = batch.Items.Length;
        Generic.ProcessFlag = toWave ? Constants.ProcessType.AudioToWave : Constants.ProcessType.WaveToAudio;
        if (progress.ShowDialog(this) == true) return true;
        if (Generic.cts?.IsCancellationRequested == true && !_isClosing)
            MessageBox.Show(this, Localization.CancelledCaption, Localization.MSGBoxAbortedCaption,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    private void ShowConversionError(Exception ex)
    {
        DebugError("[Audio] " + ex);
        MessageBox.Show(this, ex.Message, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void ShowConversionFailure(bool encoding)
    {
        if (Generic.cts?.IsCancellationRequested == true)
        {
            MessageBox.Show(this, Localization.CancelledCaption, Localization.MSGBoxAbortedCaption,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string message = encoding ? Localization.EncodeErrorCaption : Localization.DecodeErrorCaption;
        if (encoding && Generic.ATRACFlag == 2 && Utils.IsWalkmanDrmProtectedOutputFormat(Utils.GetInt("Walkman_EveryFmt_OutputFmt")))
            message += Environment.NewLine + $"TraConv: {Utils.GetWalkmanFileType(Utils.GetInt("Walkman_EveryFmt_OutputFmt"))}";
        MessageBox.Show(this, message, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static void PublishConvertedFile(string staged, string destination)
    {
        if (new FileInfo(staged).Length == 0) throw new InvalidDataException("Empty audio output.");
        if (Generic.OriginOpenFilePaths?.Any(path => string.Equals(Path.GetFullPath(path), destination, StringComparison.OrdinalIgnoreCase)) == true)
            throw new IOException("The output path matches the input file.");
        File.Move(staged, destination, overwrite: true);
    }

    private bool AudioToWaveConvert()
    {
        bool loaded = false;
        try
        {
            string[] inputs = Generic.OpenFilePaths;
            if (inputs.Any(AtracPcmPipeline.IsDsd) && !FfmpegUi.EnsureAvailable(this)) return false;
            bool fixedConvert = Utils.GetBool("FixedConvert");
            if (!SelectWaveTarget(fixedConvert)) return false;
            if (inputs.Length != Generic.InputJobs.Count)
                throw new InvalidDataException("InputJobs and OpenFilePaths length mismatch.");

            string folder = Path.Combine(Directory.GetCurrentDirectory(), "_tempAudio");
            var batch = AudioConversionBatch.ForFolder(inputs, folder, ".wav",
                AudioConversionBatch.SampleRate(Generic.WTAmethod), Utils.ATWSuffix(), preserveExisting: true);
            if (!RunAudioBatch(batch, toWave: true)) return false;

            // Publish job paths together. Cancellation must never put source paths into cleanup.
            for (int i = 0; i < batch.Items.Length; i++)
                Generic.InputJobs[i].WorkPath = batch.Items[i].Output;
            Generic.SyncPathsFromInputJobs();
            Generic.IsATW = true;
            walkmanToolStripMenuItem.Checked = false;
            ApplyWaveConversionTarget(Generic.WTAmethod, fixedConvert || inputs.Length > 1);
            loaded = true;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            ShowConversionError(ex);
            return false;
        }
        finally
        {
            if (!loaded && !_isClosing) ResetStatus();
        }
    }

    private void ApplyWaveConversionTarget(Constants.WTAType method, bool selectAllRates)
    {
        if (Generic.IsMiniDisc) return;
        // Manual single-file imports leave the previous encoder selected for 8/16/32 kHz.
        bool at3 = method is Constants.WTAType.Hz44100 or Constants.WTAType.Hz48000;
        if (!at3 && method is not (Constants.WTAType.Hz12000 or Constants.WTAType.Hz24000) &&
            !(selectAllRates && method is Constants.WTAType.Hz8000 or Constants.WTAType.Hz16000 or Constants.WTAType.Hz32000))
            return;

        string consoleKey = at3 ? "ATRAC3_Console" : "ATRAC9_Console";
        string console = method == Constants.WTAType.Hz48000 ? "1" : "0";
        string tool = at3 ? "0" : "1";
        if (Utils.GetString(consoleKey) != console || Utils.GetString("ToolStrip") != tool)
        {
            Config.Entry[consoleKey].Value = console;
            Config.Entry["ToolStrip"].Value = tool;
            Config.Save(xmlpath);
        }
        Generic.ATRACFlag = at3 ? (sbyte)0 : (sbyte)1;
        aTRAC3ATRAC3ToolStripMenuItem.Checked = at3;
        aTRAC9ToolStripMenuItem.Checked = !at3;
        toolStripDropDownButton_EF.Text = at3 ? "ATRAC3 / ATRAC3+" : "ATRAC9";
    }
}
