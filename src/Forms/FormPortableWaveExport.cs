using System.IO;

namespace ATRACTool_Reloaded;

// Modal progress for the existing Decode button when its inputs came from the portable playlist.
internal sealed class FormPortableWaveExport : Form
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly Label status = new() { Dock = DockStyle.Top, Height = 60, AutoEllipsis = true };
    private readonly TextBox details = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button action = new() { Text = "Cancel / 中止", Dock = DockStyle.Bottom, Height = 35 };
    private bool finished;
    public bool Succeeded { get; private set; }

    public FormPortableWaveExport(string[] sources, string[] destinations)
    {
        Text = "Decode → WAV"; Width = 720; Height = 380; StartPosition = FormStartPosition.CenterParent;
        Controls.Add(details); Controls.Add(status); Controls.Add(action);
        action.Click += (_, _) => { if (finished) Close(); else RequestCancel(); };
        FormClosing += (_, e) => { if (!finished) { e.Cancel = true; RequestCancel(); } };
        Shown += async (_, _) =>
        {
            var progress = new Progress<string>(message =>
            {
                if (!finished) { status.Text = message; if (details.TextLength < 32768) details.AppendText(message + Environment.NewLine); }
            });
            var diagnostics = new List<string>();
            if (sources.Any(PlaylistAudio.RequiresFfmpeg) && !FfmpegUi.EnsureAvailable(this)) {
                finished = true; action.Text = "Close / 閉じる"; status.Text = "キャンセルしました。入力は保持しています。"; cancellation.Dispose(); return;
            }
            try
            {
                var token = cancellation.Token;
                bool completed = await Task.Run(() => AudioWorkSession.TryComplete(() =>
                    PlaylistAudio.ExportWaveBatch(sources, destinations, token, message =>
                    {
                        if (message.StartsWith("FFMPEG_DIAGNOSTIC:", StringComparison.Ordinal)) diagnostics.Add(message);
                        ((IProgress<string>)progress).Report(message);
                    }), token));
                if (!completed)
                {
                    status.Text = "Cancelled / 中止しました。入力は保持されています。";
                    return;
                }
                Succeeded = true;
                status.Text = $"Completed / 完了: {destinations.Length} WAV file(s)";
                details.Text = string.Join(Environment.NewLine, destinations) + Environment.NewLine + string.Join(Environment.NewLine, diagnostics);
                if (diagnostics.Count != 0) status.Text += " — decoder messages / 復号診断あり";
            }
            catch (Exception ex) { status.Text = "Failed / 書き出しに失敗しました。入力は保持されています。"; details.Text = ex.Message; FormMain.DebugError("[Portable WAV] " + ex); if (FfmpegUi.IsMissing(ex)) FfmpegUi.OfferDownload(this); }
            finally { finished = true; action.Enabled = true; action.Text = "Close / 閉じる"; cancellation.Dispose(); }
        };
    }
    private void RequestCancel()
    {
        cancellation.Cancel(); action.Enabled = false; status.Text = "Cancelling / 中止処理中...";
    }
}
