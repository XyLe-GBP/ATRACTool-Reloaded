using ATRACTool_Reloaded.ModernUI;
using static ATRACTool_Reloaded.Common;
using static ATRACTool_Reloaded.PlaylistPlayback;

namespace ATRACTool_Reloaded;

public partial class FormPreferencesSettings
{
    private ConfigEntry? pendingPreset;
    private readonly ComboBox playlistDevice = new() { Name = "playlistOutputDevice", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, IntegralHeight = false, DropDownHeight = 240 };
    private readonly CheckBox playlistRepeat = new() { Name = "playlistRepeatAll", AutoSize = true };
    private readonly Label presetStatus = new() { Name = "presetStatus", AutoSize = true };
    private readonly Label deviceStatus = new() { Name = "playlistDeviceStatus", AutoSize = true };
    private Func<PlaylistDevice[]> deviceProvider = PlaylistPlayback.Devices;
    private HashSet<string> availableDeviceIds = new(StringComparer.Ordinal);
    private bool deviceListUnavailable;
    private bool devicesPending;

    private string PreferenceString(string key, string defaultValue = "") =>
        (pendingPreset ?? Config.Entry).Find(key)?.Value ?? defaultValue;
    private bool PreferenceBool(string key, bool defaultValue = false) => bool.TryParse(PreferenceString(key), out bool value) ? value : defaultValue;
    private int PreferenceInt(string key, int defaultValue = 0) => int.TryParse(PreferenceString(key), out int value) ? value : defaultValue;

    private void InitializePresetAndPlaybackSettings()
    {
        var presetGroup = new GroupBox { Name = "settingsPresets", Text = Text("設定プリセット", "Settings presets", "设置预设"), Dock = DockStyle.Top };
        var content = SettingsLayout.Column();
        var description = new Label { Name = "presetDescription", AutoSize = true, Text = Text(
            "この画面の設定と保存済みの変換設定を、用途別に保存・復元できます。画像・音源は含みません。読み込みは OK で確定します。",
            "Save these preferences and saved conversion settings for different tasks. Images and audio are not included. Imported settings apply when you click OK.",
            "按用途保存本页偏好和已保存的转换设置。不包含图片和音频。导入后点击 OK 才会应用。") };
        var export = new Button { Name = "saveSettingsPreset", Text = Text("プリセットを保存…", "Save preset…", "保存预设…"), AutoSize = true };
        var import = new Button { Name = "loadSettingsPreset", Text = Text("プリセットを読み込み…", "Load preset…", "加载预设…"), AutoSize = true };
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        buttons.Controls.AddRange([export, import]);
        SettingsLayout.Add(content, description); SettingsLayout.Add(content, buttons); SettingsLayout.Add(content, presetStatus, 0);
        presetGroup.Controls.Add(content);
        content.Layout += (_, _) => {
            int width = Math.Max(1, content.ClientSize.Width - content.Padding.Horizontal);
            description.MaximumSize = presetStatus.MaximumSize = new Size(width, 0);
        };
        content.SizeChanged += (_, _) => presetGroup.Height = content.Height + presetGroup.DisplayRectangle.Top + presetGroup.Padding.Bottom;
        var general = (TableLayoutPanel)tabPageGeneral.Controls.Find("generalSettingsLayout", true).Single();
        presetGroup.TabIndex = general.Controls.Count;
        SettingsLayout.Add(general, presetGroup);
        export.Click += (_, _) => ExportPreset();
        import.Click += (_, _) => ImportPreset();
        SettingsHelp.AddMissing(toolTip_Description, presetGroup, description.Text, description.Text, description.Text);
        SettingsHelp.CopyMissing(toolTip_Description, presetGroup, description, presetStatus);
        SettingsHelp.AddMissing(toolTip_Description, export,
            "現在の編集内容と保存済み変換設定をプリセットファイルへ保存します。アプリ設定自体は変更しません。デバッグ・旧設定・メイン画面の選択は対象外です。",
            "Save current edits and saved conversion settings to a preset file without applying them. Debug, retired settings and main-window selections are excluded.",
            "将当前编辑内容和已保存的转换设置另存为预设，不立即应用。调试、旧设置和主窗口选择不包含在内。");
        SettingsHelp.AddMissing(toolTip_Description, import,
            "プリセットを検証してこの画面へ読み込みます。OK で適用し、キャンセルで破棄します。適用前の設定ファイルを別名でバックアップします。",
            "Validate and stage a preset. OK applies it; Cancel discards it. The previous configuration file is backed up under a new name before applying.",
            "验证并加载预设。OK 应用，取消则放弃。应用前会以新文件名备份原设置文件。");

        var tab = new TabPage("Playlist") { Name = "tabPagePlaylist", Padding = Padding.Empty };
        tabControl1.TabPages.Insert(tabControl1.TabPages.IndexOf(tabPageAdvanced), tab);
        var layout = SettingsLayout.Column(); layout.Padding = new Padding(8, 8, 8, 16);
        var deviceLabel = new Label { AutoSize = true, Text = Text("出力デバイス", "Output device", "输出设备") };
        var refresh = new Button { Name = "refreshPlaylistDevices", Text = Text("更新", "Refresh", "刷新"), AutoSize = true };
        playlistRepeat.Text = Text("全曲リピート", "Repeat all tracks", "全部循环播放");
        SettingsLayout.Add(layout, deviceLabel); SettingsLayout.Add(layout, SettingsLayout.Row(playlistDevice, refresh));
        SettingsLayout.Add(layout, deviceStatus); SettingsLayout.Add(layout, playlistRepeat);
        layout.Layout += (_, _) => deviceStatus.MaximumSize = new Size(Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal), 0);
        InitializePlaylistSessionSettings(layout);
        InitializePlaylistPolicies(layout);
        tab.Controls.Add(new ModernSettingsScroller(layout, "Playlist") { Name = "playlistSettingsScroller" });
        tabControl1.Selected += (_, e) =>
        {
            if (e.TabPage == tab && devicesPending) LoadSavedPlaylistDevice();
        };
        refresh.Click += (_, _) => RefreshDevices((playlistDevice.SelectedItem as PlaylistDevice)?.Id ?? PreferenceString(DeviceKey),
            (playlistDevice.SelectedItem as PlaylistDevice)?.Name ?? PreferenceString(DeviceNameKey));
        playlistDevice.SelectedIndexChanged += (_, _) => UpdateDeviceStatus();
        SettingsHelp.AddMissing(toolTip_Description, playlistDevice,
            "プレイリスト専用の出力先です。OK 後、次に再生を開始する曲から適用します。指定機器が使えないときは通知して既定出力を使用します。LPC の設定は変えません。",
            "Output for playlist playback. Applies to the next track started after OK. If unavailable, a notice is shown and the default output is used. LPC settings are unchanged.",
            "仅用于播放列表。点击 OK 后，下次开始播放曲目时生效。设备不可用时显示提示并使用默认输出，不改变 LPC 设置。");
        SettingsHelp.CopyMissing(toolTip_Description, playlistDevice, deviceLabel, deviceStatus);
        SettingsHelp.AddMissing(toolTip_Description, refresh, "接続中の出力デバイスを再検索します。現在の選択は維持します。", "Rescan connected output devices, keeping the selection.", "重新扫描已连接的输出设备，保留当前选择。");
        SettingsHelp.AddMissing(toolTip_Description, playlistRepeat,
            "最終曲が正常に終了すると先頭曲を再生します。1 曲だけならその曲を繰り返します。停止・キャンセル・閉じる操作では再開しません。エラー時は「再生・復号エラー時」の設定に従います。",
            "After the last track ends normally, play the first track again. A single track repeats itself. Stop, cancellation and closing do not restart playback. Errors follow the playback/decoding error setting.",
            "最后一曲正常结束后重新播放第一曲；只有一曲时重复该曲。停止、取消和关闭不会重新播放。出错时遵循播放或解码错误设置。");
    }

    private void LoadPlaybackPreferences()
    {
        playlistRepeat.Checked = PreferenceBool(RepeatKey);
        LoadPlaylistSessionSettings();
        LoadPlaylistPolicies();
        devicesPending = true;
        if (tabControl1.SelectedTab?.Name == "tabPagePlaylist") LoadSavedPlaylistDevice();
    }

    private void LoadSavedPlaylistDevice()
    {
        RefreshDevices(PreferenceString(DeviceKey), PreferenceString(DeviceNameKey));
        devicesPending = false;
    }

    private void RefreshDevices(string id, string name)
    {
        var entries = new List<PlaylistDevice> { new("", Text("システムの既定出力", "System default output", "系统默认输出")) };
        string? enumerationError = null;
        try { entries.AddRange(deviceProvider()); }
        catch (Exception ex) { enumerationError = ex.Message; FormMain.DebugWarn("[Playlist device enumeration] " + ex.Message); }
        availableDeviceIds = entries.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        deviceListUnavailable = enumerationError is not null;
        bool missing = !string.IsNullOrEmpty(id) && entries.All(d => d.Id != id);
        if (missing) entries.Add(new(id, string.IsNullOrEmpty(name) ? id : name));
        playlistDevice.BeginUpdate();
        try
        {
            playlistDevice.Items.Clear(); playlistDevice.Items.AddRange(entries.Cast<object>().ToArray());
            playlistDevice.SelectedIndex = Math.Max(0, entries.FindIndex(d => d.Id == id));
        }
        finally { playlistDevice.EndUpdate(); }
        UpdateDeviceStatus();
    }

    private void UpdateDeviceStatus()
    {
        string id = (playlistDevice.SelectedItem as PlaylistDevice)?.Id ?? "";
        bool missing = !string.IsNullOrEmpty(id) && !availableDeviceIds.Contains(id);
        deviceStatus.Text = missing ? Text("保存済みデバイスは未接続です。再生時は既定出力を使用します。", "The saved device is disconnected. Playback will use the default output.", "已保存的设备未连接，播放时将使用默认输出。") :
            deviceListUnavailable ? Text("デバイス一覧を取得できません。更新で再試行できます。", "Could not list devices. Use Refresh to retry.", "无法获取设备列表，可点击刷新重试。") :
            Text("指定したデバイスは WASAPI 共有モードで使用します。", "Selected devices use WASAPI shared mode.", "指定设备使用 WASAPI 共享模式。");
    }

    private void SavePlaybackPreferences(ConfigEntry candidate)
    {
        var device = devicesPending ? null : playlistDevice.SelectedItem as PlaylistDevice;
        candidate[DeviceKey].Value = device?.Id ?? PreferenceString(DeviceKey);
        candidate[DeviceNameKey].Value = device is null ? PreferenceString(DeviceNameKey) : string.IsNullOrEmpty(device.Id) ? "" : device.Name;
        candidate[RepeatKey].Value = playlistRepeat.Checked.ToString();
        WritePlaylistSessionSettings(candidate);
        WritePlaylistPolicies(candidate);
    }

    private void StagePreset(string filename)
    {
        ConfigEntry before = CapturePreferenceValues();
        ConfigEntry candidate = SettingsPresets.Merge(before, SettingsPresets.Read(filename));
        try { pendingPreset = candidate; LoadPreferenceControls(); }
        catch { pendingPreset = before; LoadPreferenceControls(); throw; }
        presetStatus.Text = Text("読み込み済み: ", "Loaded: ", "已加载：") + System.IO.Path.GetFileName(filename) +
            Text(" — OK で適用、キャンセルで破棄", " — OK to apply, Cancel to discard", " — OK 应用，取消放弃");
    }

    private static string PresetFilter => "ATRACTool settings preset (*" + SettingsPresets.Extension + ")|*" + SettingsPresets.Extension;
    private void ExportPreset()
    {
        using var dialog = new SaveFileDialog { Filter = PresetFilter, DefaultExt = "atracpreset.json", AddExtension = true, OverwritePrompt = true, FileName = "My settings" + SettingsPresets.Extension };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { SettingsPresets.Write(dialog.FileName, CapturePreferenceValues()); presetStatus.Text = Text("保存済み: ", "Saved: ", "已保存：") + System.IO.Path.GetFileName(dialog.FileName); }
        catch (Exception ex) { ShowPresetError(ex); }
    }
    private void ImportPreset()
    {
        using var dialog = new OpenFileDialog { Filter = PresetFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { StagePreset(dialog.FileName); }
        catch (Exception ex) { ShowPresetError(ex); }
    }
    private void ShowPresetError(Exception ex) => MessageBox.Show(this,
        Text("設定を保存・読み込みできません。現在の設定は変更していません。\n", "Could not save or load settings. Current settings were not changed.\n", "无法保存或加载设置，当前设置未更改。\n") + ex.Message,
        Text("設定プリセット", "Settings presets", "设置预设"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
