using ATRACTool_Reloaded.ModernUI;
using static ATRACTool_Reloaded.Common;
using static ATRACTool_Reloaded.PlaylistPlayback;

namespace ATRACTool_Reloaded;

public partial class FormPreferencesSettings
{
    private readonly ComboBox playlistVolumeMode = new() { Name = "playlistVolumeMode", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly NumericUpDown playlistStartVolume = new() { Name = "playlistStartVolume", Minimum = 0, Maximum = 100, Value = 100, Width = 90, TextAlign = HorizontalAlignment.Right };
    private readonly CheckBox playlistRememberPlacement = new() { Name = "playlistRememberPlacement", AutoSize = true };

    private void InitializePlaylistSessionSettings(TableLayoutPanel layout)
    {
        var modeLabel = new Label { AutoSize = true, Text = Text("開始時の音量", "Volume on opening", "打开时的音量") };
        playlistVolumeMode.Items.AddRange(new object[] {
            Text("毎回、開始音量を使う", "Always use the starting volume", "每次使用起始音量"),
            Text("前回の音量を記憶・復元する", "Remember and restore the last volume", "记住并恢复上次音量") });
        var startLabel = new Label { AutoSize = true, Text = Text("開始音量（前回音量が未記録の場合も使用）", "Starting volume (also used if none was saved)", "起始音量（未保存上次音量时也使用）") };
        var percent = new Label { Text = "%", AutoSize = true, Anchor = AnchorStyles.Left };
        var volumeRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        volumeRow.Controls.AddRange([playlistStartVolume, percent]);
        playlistRememberPlacement.Text = Text("ウインドウの位置とサイズを記憶する", "Remember window position and size", "记住窗口位置和大小");
        SettingsLayout.Add(layout, modeLabel, 0); SettingsLayout.Add(layout, playlistVolumeMode);
        SettingsLayout.Add(layout, startLabel, 0); SettingsLayout.Add(layout, volumeRow);
        SettingsLayout.Add(layout, playlistRememberPlacement);
        // Bounded labels participate in the theme's wrapped-text rendering.
        layout.Layout += (_, _) => {
            var width = Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal);
            modeLabel.MaximumSize = startLabel.MaximumSize = new Size(width, 0);
        };
        SettingsHelp.AddMissing(toolTip_Description, playlistVolumeMode,
            "次に開くプレイリストの音量を選びます。「前回」はウインドウを閉じたときの音量を復元し、未記録なら開始音量を使います。OK で保存します。",
            "Choose the volume for the next playlist window. Last volume restores the level saved when closing; if none was saved, starting volume is used. Save with OK.",
            "选择下次打开播放列表时的音量。上次音量在关闭窗口时保存；尚未保存时使用起始音量。点击 OK 保存。");
        SettingsHelp.CopyMissing(toolTip_Description, playlistVolumeMode, modeLabel);
        SettingsHelp.AddMissing(toolTip_Description, playlistStartVolume,
            "0～100% で指定します。0% は無音、100% は従来の音量です。再生中はプレイリスト内でも調整できます。Windows や他アプリの音量、書き出す WAV は変更しません。",
            "Set 0–100%. 0% is silence; 100% preserves the original level. Adjust it in the playlist during playback. Windows volume, other apps and exported WAV files are unchanged.",
            "设置为 0–100%。0% 为静音，100% 保持原始音量。播放时也可在播放列表中调整，不影响 Windows、其他应用或导出的 WAV。");
        SettingsHelp.CopyMissing(toolTip_Description, playlistStartVolume, startLabel, percent);
        SettingsHelp.AddMissing(toolTip_Description, playlistRememberPlacement,
            "閉じるときの通常サイズと位置を次回復元します。最大化は復元し、最小化状態では開きません。モニターがなくなった場合や画面外の場合は、現在の画面内へ収めます。",
            "Restore the normal size and position saved on close. Maximized state is restored; minimized state is never restored. Removed monitors and off-screen positions are adjusted to the current work area.",
            "恢复关闭时保存的正常大小和位置。可恢复最大化，但不会以最小化状态打开。显示器移除或位置超出屏幕时会调整到当前工作区内。");
    }

    private void LoadPlaylistSessionSettings()
    {
        playlistVolumeMode.SelectedIndex = PreferenceBool(PlaylistSessionSettings.RememberVolumeKey) ? 1 : 0;
        playlistStartVolume.Value = PlaylistSessionSettings.ValidVolume(PreferenceString(PlaylistSessionSettings.StartVolumeKey), 100);
        playlistRememberPlacement.Checked = PreferenceBool(PlaylistSessionSettings.RememberPlacementKey);
    }

    private void WritePlaylistSessionSettings(ConfigEntry candidate)
    {
        // Remembered playback state belongs to this machine, not to a preset or
        // to the older draft held by an already open preferences dialog.
        foreach (string key in new[] { PlaylistSessionSettings.LastVolumeKey, PlaylistSessionSettings.PlacementKey })
            if (Config.Entry.Exists(key)) candidate[key].Value = Utils.GetString(key);
        candidate[PlaylistSessionSettings.StartVolumeKey].Value = ((int)playlistStartVolume.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
        candidate[PlaylistSessionSettings.RememberVolumeKey].Value = (playlistVolumeMode.SelectedIndex == 1).ToString();
        candidate[PlaylistSessionSettings.RememberPlacementKey].Value = playlistRememberPlacement.Checked.ToString();
    }
}
