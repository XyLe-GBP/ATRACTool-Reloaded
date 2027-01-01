namespace ATRACTool_Reloaded;

// All progress, logging, cancellation and close handling are shared with FormProgress.
internal sealed class FormFfmpegDownload : FormProgress
{
    public FormFfmpegDownload() : base(ffmpegDownload: true) { }
}
