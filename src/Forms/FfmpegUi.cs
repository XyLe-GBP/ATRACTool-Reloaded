namespace ATRACTool_Reloaded;
internal static class FfmpegUi
{
    public static bool IsMissing(Exception error) => error is FfmpegMissingException ||
        (error is AggregateException aggregate && aggregate.InnerExceptions.Any(IsMissing)) ||
        (error.InnerException is not null && IsMissing(error.InnerException));
    public static bool EnsureAvailable(IWin32Window owner)
    {
        try { FfmpegDependency.Resolve(); return true; }
        catch (FfmpegMissingException) { return OfferDownload(owner, false); }
        catch (Exception ex) { MessageBox.Show(owner, ex.Message, "FFmpeg", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
    }
    public static bool OfferDownload(IWin32Window owner, bool retryRequired = true)
    {
        MessageBox.Show(owner, "FFmpegが存在しません。ダウンロードしてください", "FFmpeg", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        using var download = new FormFfmpegDownload(); download.ShowDialog(owner);
        if (!download.FfmpegReady) return false;
        if (retryRequired) MessageBox.Show(owner, "FFmpegを準備しました。直前の操作をもう一度実行してください。完了済みの出力は上書きしません。", "FFmpeg", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return true;
    }
}
