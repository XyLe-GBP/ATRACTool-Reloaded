using System.IO;
using ATRACTool_Reloaded.Localizable;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

public partial class FormMain
{
    private void OpenInputSelection(IEnumerable<string> paths, bool explicitPlaylist = false)
    {
        InputOpenSelection selection;
        bool playlist;
        try
        {
            selection = InputOpenSelection.Create(paths);
            bool? decision = selection.ChoosePlaylist(explicitPlaylist, Utils.GetBool("SkipPortablePlaylistConfirmation", true), portable =>
            {
                string message = portable
                    ? "ATRAC1 / OMA をプレイリストモードで再生しますか？\n「いいえ」またはキャンセルは今回の読み込みを中止し、現在の状態を保持します。"
                    : "プレイリストモードで開きますか？";
                DialogResult choice = MessageBox.Show(this, message, "ファイルを開く", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                return choice == DialogResult.Yes ? true : choice == DialogResult.No ? false : (bool?)null;
            });
            if (decision is null) return;
            playlist = decision.Value;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (playlist)
        {
            var player = new WindowPortablePlaylist(selection.Files, autoPlay: true);
            player.ReportSkippedFiles(selection.SkippedFiles);
            ShowExplicitPlaylist(player);
        }
        else OpenLegacyInputFiles(selection);
    }

    private void OpenLegacyInputFiles(InputOpenSelection selection)
    {
        ResetToInitialState();
        Generic.OpenFilePaths = selection.Files.ToArray();
        Generic.OriginOpenFilePaths = selection.Files.ToArray();
        Generic.IsLoadFolder = selection.FolderRoot is not null;
        Generic.LoadFolderRootPath = selection.FolderRoot;
        Generic.BuildInputJobsFromPaths(Generic.OpenFilePaths, Generic.OriginOpenFilePaths);
        int count = selection.Files.Length;
        Generic.IsOpenMulti = count > 1;
        Generic.MultipleLoopStarts = new int[count];
        Generic.MultipleLoopEnds = new int[count];
        Generic.MultipleFilesLoopOKFlags = new bool[count];
        Generic.ATRACMetadataBuffers = new int[3];
        Generic.ATRACMultiMetadataBuffer = new int[count, 3];
        var first = new FileInfo(selection.Files[0]);
        ReadStatus();
        label_Filepath.Text = first.FullName;
        label_Sizetxt.Text = string.Format(Localization.FileSizeCaption, first.Length / 1024, first.Length);
        closeFileCToolStripMenuItem.Enabled = true;

        switch (first.Extension.ToUpperInvariant())
        {
            case ".AT3":
            case ".AT9":
                sbyte format = first.Extension.Equals(".at3", StringComparison.OrdinalIgnoreCase) ? (sbyte)0 : (sbyte)1;
                if (count == 1) ReadSingleAtracMetadataForLoad(selection.Files[0], format);
                else ReadMultipleAtracMetadataForLoad(selection.Files, format);
                label_Formattxt.Text = format == 0 ? Localization.ATRAC3FormatCaption : Localization.ATRAC9FormatCaption;
                FormatSorter(false);
                break;
            case ".NUS3BANK":
            case ".NUB2":
                PrepareNus3BankFormat(selection.Files[0]);
                break;
            default:
                bool allWave = selection.Files.All(path => Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase));
                FormatSorter(true, !allWave || Utils.GetBool("ForceConvertWaveOnly", false));
                break;
        }
        if (selection.SkippedFiles.Length > 0 && Generic.OpenFilePaths is not null)
        {
            toolStripStatusLabel_Status.Text += $" / 対象外ファイル {selection.SkippedFiles.Length} 件を除外（詳細はマウスを重ねて表示）";
            toolStripStatusLabel_Status.ToolTipText = string.Join(Environment.NewLine, selection.SkippedFiles);
            if (toolStripStatusLabel_Status.Owner is ToolStrip strip) strip.ShowItemToolTips = true;
            foreach (string skipped in selection.SkippedFiles) DebugInfo("[Input] Skipped non-audio file: " + skipped);
        }
    }
}
