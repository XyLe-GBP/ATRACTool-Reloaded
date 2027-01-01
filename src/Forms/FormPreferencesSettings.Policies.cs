using ATRACTool_Reloaded.ModernUI;
using static ATRACTool_Reloaded.Common;
using static ATRACTool_Reloaded.PlaylistPlayback;

namespace ATRACTool_Reloaded;

public partial class FormPreferencesSettings
{
    private readonly NumericUpDown playlistCacheLimit = new() { Name = "playlistCacheLimit", Minimum = 0, Maximum = PlaylistPolicies.MaximumMiB, Width = 120, ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right };
    private readonly ComboBox playlistErrorAction = new() { Name = "playlistErrorAction", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly CheckBox playlistDuplicateNotice = new() { Name = "playlistDuplicateNotice", AutoSize = true };

    private void InitializePlaylistPolicies(TableLayoutPanel layout)
    {
        var cacheLabel = new Label { AutoSize = true, Text = Text("一時 WAV の保持上限（MiB、0 = 無制限）", "Temporary WAV retention (MiB; 0 = unlimited)", "临时 WAV 保留上限（MiB，0 = 无限制）") };
        var cacheDescription = new Label { AutoSize = true, Text = Text(
            "古い未使用 WAV から解放し、必要時に再復号します。使用中・復号中は保護するため、一時的に上限を超える場合があります。",
            "Older unused WAVs are released and decoded again when needed. In-use and decoding files are protected, so usage may temporarily exceed the limit.",
            "先释放较早使用且当前空闲的 WAV，需要时重新解码。使用中及解码中的文件受保护，因此可能暂时超出上限。") };
        var errorLabel = new Label { AutoSize = true, Text = Text("再生・復号エラー時", "On playback or decoding error", "播放或解码出错时") };
        playlistErrorAction.Items.AddRange(new object[] { Text("停止する", "Stop", "停止"), Text("次の曲へ進む", "Skip to the next track", "跳到下一曲") });
        playlistDuplicateNotice.Text = Text("同じファイルの再追加時に通知する", "Notify when the same file is added again", "再次添加同一文件时通知");
        SettingsLayout.Add(layout, cacheLabel, 0); SettingsLayout.Add(layout, playlistCacheLimit);
        SettingsLayout.Add(layout, cacheDescription);
        SettingsLayout.Add(layout, errorLabel, 0); SettingsLayout.Add(layout, playlistErrorAction);
        SettingsLayout.Add(layout, playlistDuplicateNotice);
        layout.Layout += (_, _) => {
            int width = Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal);
            cacheLabel.MaximumSize = cacheDescription.MaximumSize = errorLabel.MaximumSize = new Size(width, 0);
        };
        SettingsHelp.AddMissing(toolTip_Description, playlistCacheLimit,
            "0 は無制限です。1 MiB = 1,048,576 バイト。このウインドウの復号済み WAV 合計を対象に、最近使っていないものから解放します。再生用に開いている WAV（再生終了後・一時停止中を含む）、復号中のファイル、元音源は削除しません。変換中の作業ファイルは上限の対象外です。空き容量が不足すると安全に失敗し、無制限には切り替えません。OK 後、次の曲開始・停止時から適用します。",
            "0 is unlimited. 1 MiB = 1,048,576 bytes. Limit completed WAVs in this window, releasing least recently used files first. Open playback WAVs (including paused or ended tracks), decoding files and source audio are never removed. Decoder working files are outside this limit. Insufficient disk space fails safely without disabling the limit. After OK, applies on the next track start or stop.",
            "0 表示无限制。1 MiB = 1,048,576 字节。限制本窗口中已解码 WAV 的总大小，优先释放最久未使用的文件。不删除为播放打开的 WAV（包括暂停或播放结束）、解码中的文件及源音频。解码工作文件不计入此上限。空间不足时安全失败，不会自动取消上限。点击 OK 后，下次开始曲目或停止时生效。");
        SettingsHelp.CopyMissing(toolTip_Description, playlistCacheLimit, cacheLabel, cacheDescription);
        SettingsHelp.AddMissing(toolTip_Description, playlistErrorAction,
            "既定は停止です。「次の曲」はエラー行を残して次を試します。全曲リピート時も、連続して失敗した同じ行は再試行せず、候補がなくなると停止します。正常に最後まで再生するか、手動で再生・曲を選ぶと失敗履歴をリセットします。停止・キャンセル・閉じる操作では次曲へ進みません。",
            "Stop is the default. Skip keeps the failed row and tries the next track. Even with Repeat all, a row is tried only once in a consecutive failure chain; playback stops when none remain. A normal track end or manual play/selection resets the chain. Stop, cancellation and closing never skip forward.",
            "默认停止。跳过时保留出错行并尝试下一曲。即使全部循环播放，连续失败期间每行也只尝试一次；无可尝试曲目时停止。正常播放到结尾或手动播放/选曲会清除失败记录。停止、取消和关闭操作不会跳到下一曲。");
        SettingsHelp.CopyMissing(toolTip_Description, playlistErrorAction, errorLabel);
        SettingsHelp.AddMissing(toolTip_Description, playlistDuplicateNotice,
            "既定は有効です。絶対パスを大文字・小文字を区別せず比較します。同時に選んだ中の重複も通知対象です。追加はすべて維持し、画面下部に件数と詳細ボタンを表示します。同名でも別フォルダーなら別の曲として扱い、リンク先やファイル内容は比較しません。",
            "Enabled by default. Compare normalized absolute paths without case sensitivity, including repeats in one selection. All additions are kept; a count and details button appear below the playlist. Same names in different folders are distinct. Link targets and file contents are not compared.",
            "默认启用。比较规范化的绝对路径，不区分大小写，也检测一次选择中的重复。保留所有添加项，在列表下方显示数量和详情按钮。不同文件夹中的同名文件视为不同曲目，不比较链接目标或文件内容。");
    }
    private void LoadPlaylistPolicies()
    {
        playlistCacheLimit.Value = PlaylistPolicies.LimitMiB(PreferenceString(PlaylistPolicies.CacheKey));
        playlistErrorAction.SelectedIndex = PreferenceString(PlaylistPolicies.ErrorKey) == "Next" ? 1 : 0;
        playlistDuplicateNotice.Checked = PreferenceBool(PlaylistPolicies.DuplicateKey, true);
    }
    private void WritePlaylistPolicies(ConfigEntry candidate)
    {
        candidate[PlaylistPolicies.CacheKey].Value = ((int)playlistCacheLimit.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
        candidate[PlaylistPolicies.ErrorKey].Value = playlistErrorAction.SelectedIndex == 1 ? "Next" : "Stop";
        candidate[PlaylistPolicies.DuplicateKey].Value = playlistDuplicateNotice.Checked.ToString();
    }
}
