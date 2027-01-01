using System.IO;
using System.Windows.Forms;

namespace ATRACTool_Reloaded;

internal sealed class FormPortableEncode : Form
{
    private readonly ListBox files = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true };
    private readonly ComboBox profile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly TextBox log = new() { Dock = DockStyle.Bottom, Height = 170, Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true };
    private readonly Button start = new() { Text = "Convert / 変換", AutoSize = true };
    private readonly Button add = new() { Text = "Add / 追加", AutoSize = true };
    private readonly Button cancel = new() { Text = "Cancel / 中止", AutoSize = true, Enabled = false };
    private CancellationTokenSource? cancellation;
    private Task<bool>? work;
    private bool closeAfterWork;

    public FormPortableEncode()
    {
        Text = "PCM / FLAC / DSD → AEA / Walkman OMA";
        Width = 900; Height = 560; MinimumSize = new(680, 420); StartPosition = FormStartPosition.CenterParent;
        profile.Items.AddRange(["MiniDisc SP — ATRAC1 / AEA", "Walkman — ATRAC3plus 352 kbps / OMA"]); profile.SelectedIndex = 0;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        actions.Controls.AddRange([add, profile, start, cancel]);
        var description = new Label { Dock = DockStyle.Top, Height = 60, Text = "PCM preprocessing → ONE final lossy ATRAC encode.\nWAV / 24-bit FLAC / DSF / DFF. No intermediate ATRAC. OMA uses atracdenc (device compatibility unverified; no cover/tag copying)." };
        Controls.Add(files); Controls.Add(log); Controls.Add(description); Controls.Add(actions);
        add.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "PCM / FLAC / DSD|*.wav;*.flac;*.dsf;*.dff", Multiselect = true, RestoreDirectory = true };
            if (picker.ShowDialog(this) == DialogResult.OK) files.Items.AddRange(picker.FileNames);
        };
        start.Click += async (_, _) => await StartConversionAsync();
        cancel.Click += (_, _) => cancellation?.Cancel();
        FormClosing += (_, e) => { if (work is not null) { e.Cancel = true; closeAfterWork = true; cancellation?.Cancel(); } };
    }

    private async Task StartConversionAsync()
    {
        if (files.Items.Count == 0 || work is not null) return;
        using var folder = new FolderBrowserDialog { Description = "Output directory / 出力フォルダー" };
        if (folder.ShowDialog(this) != DialogResult.OK) return;
        PortableAtracKind kind = profile.SelectedIndex == 0 ? PortableAtracKind.Aea : PortableAtracKind.WalkmanAtrac3Plus;
        string[] inputs = files.Items.Cast<string>().ToArray();
        if ((kind == PortableAtracKind.WalkmanAtrac3Plus || inputs.Any(AtracPcmPipeline.IsDsd)) && !FfmpegUi.EnsureAvailable(this)) return;
        cancellation = new CancellationTokenSource();
        CancellationToken token = cancellation.Token;
        string outputDirectory = folder.SelectedPath;
        var progress = new Progress<string>(value => { if (!IsDisposed) { log.AppendText(value + Environment.NewLine); FormMain.DebugInfo(value); } });
        add.Enabled = start.Enabled = profile.Enabled = false; cancel.Enabled = true;
        try
        {
            work = Task.Run(() => AudioWorkSession.TryComplete(() =>
            {
                foreach (string input in inputs)
                {
                    token.ThrowIfCancellationRequested();
                    string extension = kind == PortableAtracKind.Aea ? ".aea" : ".oma";
                    string stem = Path.Combine(outputDirectory, Path.GetFileNameWithoutExtension(input));
                    string destination = stem + extension;
                    for (int index = 2; File.Exists(destination); index++) destination = stem + $" ({index})" + extension;
                    ((IProgress<string>)progress).Report("Source: " + input);
                    AtracPcmPipeline.Encode(input, destination, kind, token, value => ((IProgress<string>)progress).Report(value));
                    ((IProgress<string>)progress).Report("Saved / 保存: " + destination);
                }
            }, token));
            if (await work)
                log.AppendText("Complete / 完了" + Environment.NewLine);
            else
                log.AppendText("Cancelled / 中止。Completed outputs are retained; partial outputs are removed." + Environment.NewLine);
        }
        catch (Exception ex) { log.AppendText("Failed / 失敗: " + ex.Message + Environment.NewLine); if (FfmpegUi.IsMissing(ex)) FfmpegUi.OfferDownload(this); }
        finally
        {
            cancellation.Dispose(); cancellation = null; work = null;
            add.Enabled = start.Enabled = profile.Enabled = true; cancel.Enabled = false;
            if (closeAfterWork) Close();
        }
    }
}
