using static ATRACTool_Reloaded.Common;
using ATRACTool_Reloaded.ModernUI;

namespace ATRACTool_Reloaded;

public partial class FormPreferencesSettings
{
    private readonly CheckBox skipPortableQuestion = new() { Text = "ATRAC1やOMAをプレイリストモードで再生するかどうかの確認を無視する", AutoSize = true };
    private readonly CheckBox playlistBackground = new() { Text = "プレイリストウインドウに独自の背景画像を設定する", AutoSize = true };
    private readonly TextBox playlistBackgroundPath = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly Button playlistBackgroundBrowse = new() { Text = "選択…", AutoSize = true };
    private readonly Button playlistBackgroundClear = new() { Text = "解除", AutoSize = true };

    private void InitializePlaylistPreferences()
    {
        // Reuse the existing controls/events and let text determine each row's height.
        var general = SettingsLayout.Column();
        general.Name = "generalSettingsLayout";
        general.Padding = new Padding(8, 8, 8, 16);
        var theme = SettingsLayout.Column();
        var themeChoices = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        themeChoices.Controls.Add(radioButton_ThemeLight);
        themeChoices.Controls.Add(radioButton_ThemeDark);
        SettingsLayout.Add(theme, checkBox_FollowSystemTheme);
        SettingsLayout.Add(theme, themeChoices, 0);
        groupBox_Theme.Controls.Add(theme);
        theme.SizeChanged += (_, _) => groupBox_Theme.Height = theme.Height + groupBox_Theme.DisplayRectangle.Top + groupBox_Theme.Padding.Bottom;
        foreach (Control control in new Control[] { checkBox_Checkupdate, checkBox_Hidesplash, checkBox_ATRACEncodeSource, groupBox_Theme, checkBox_Splashimg })
            SettingsLayout.Add(general, control);
        SettingsLayout.Add(general, SettingsLayout.Row(textBox_Splashimg, button_Splashimg));
        SettingsLayout.Add(general, skipPortableQuestion);
        SettingsLayout.Add(general, playlistBackground);
        SettingsLayout.Add(general, SettingsLayout.Row(playlistBackgroundPath, playlistBackgroundBrowse, playlistBackgroundClear));
        tabPageGeneral.AutoScroll = false;
        tabPageGeneral.Padding = Padding.Empty;
        tabPageGeneral.Controls.Add(new ModernSettingsScroller(general));

        var advanced = SettingsLayout.Column();
        advanced.Name = "advancedSettingsLayout";
        advanced.Padding = new Padding(8);
        foreach (Control control in new Control[] { checkBox_FasterATRAC, checkBox_ForceConvertWaveOnly, checkBox_Fixconvert, comboBox_Fixconvert })
            SettingsLayout.Add(advanced, control);
        void Latency(Label label, ComboBox value)
        {
            label.AutoSize = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
            SettingsLayout.Add(advanced, SettingsLayout.Row(label, value));
        }
        Latency(label_DSBuffers, comboBox_DSBuffers);
        Latency(label_DSLatency, comboBox_DSLatencys);
        Latency(label_WASAPILatencyS, comboBox_WASAPILatencysS);
        Latency(label_WASAPILatencyE, comboBox_WASAPILatencysE);
        SettingsLayout.Add(advanced, checkBox_debug, 0);
        tabPageAdvanced.AutoScroll = false;
        tabPageAdvanced.Padding = Padding.Empty;
        tabPageAdvanced.Controls.Add(advanced);
        SettingsLayout.MakeResizable(this, tabControl1, button_OK, button_Cancel);

        bool fitting = false;
        void FitAdvanced()
        {
            if (fitting || IsDisposed) return;
            fitting = true;
            try
            {
                // No scrolling on Advanced: reserve the measured height, including
                // translated/wrapped labels, rather than merely hiding scrollbars.
                int height = advanced.GetPreferredSize(new Size(tabPageAdvanced.ClientSize.Width, 0)).Height;
                int chrome = Height - ClientSize.Height + Controls["settingsFooter"]!.PreferredSize.Height +
                    tabControl1.Height - tabControl1.DisplayRectangle.Height;
                MinimumSize = new Size(MinimumSize.Width, Math.Max(MinimumSize.Height, height + chrome));
            }
            finally { fitting = false; }
        }
        advanced.Layout += (_, _) => FitAdvanced();
        FontChanged += (_, _) => FitAdvanced();
        DpiChanged += (_, _) => FitAdvanced();
        FitAdvanced();
        playlistBackground.CheckedChanged += (_,_) => { playlistBackgroundBrowse.Enabled = playlistBackground.Checked; playlistBackgroundPath.Enabled = playlistBackground.Checked; };
        playlistBackgroundBrowse.Click += (_,_) => {
            using var dialog = new OpenFileDialog { Filter = "画像 (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp", CheckFileExists = true };
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try { _ = PlaylistAppearance.Load(dialog.FileName); playlistBackgroundPath.Text = dialog.FileName; }
            catch(Exception ex) { MessageBox.Show(this,"背景画像を読み込めません。\n"+ex.Message,"背景画像",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        };
        playlistBackgroundClear.Click += (_,_) => ClearPlaylistBackground();
    }
    private void ClearPlaylistBackground() { playlistBackground.Checked = false; playlistBackgroundPath.Clear(); }
    private void LoadPlaylistPreferences()
    {
        skipPortableQuestion.Checked = PreferenceBool("SkipPortablePlaylistConfirmation",true);
        playlistBackground.Checked = PreferenceBool(PlaylistAppearance.EnabledKey,false);
        playlistBackgroundPath.Text = PreferenceString(PlaylistAppearance.PathKey);
        playlistBackgroundBrowse.Enabled = playlistBackground.Checked; playlistBackgroundPath.Enabled = playlistBackground.Checked;
    }
    private bool ValidatePlaylistPreferences()
    {
        if(!playlistBackground.Checked)return true;
        try { _ = PlaylistAppearance.Load(playlistBackgroundPath.Text); return true; }
        catch(Exception ex) { MessageBox.Show(this,"背景画像を選択するか、設定を無効にしてください。\n"+ex.Message,"背景画像",MessageBoxButtons.OK,MessageBoxIcon.Warning); return false; }
    }
    private void SavePlaylistPreferences() => WritePlaylistPreferences(Config.Entry);
    private void WritePlaylistPreferences(ConfigEntry candidate)
    {
        candidate["SkipPortablePlaylistConfirmation"].Value=skipPortableQuestion.Checked.ToString();
        candidate[PlaylistAppearance.EnabledKey].Value=playlistBackground.Checked.ToString();
        candidate[PlaylistAppearance.PathKey].Value=playlistBackgroundPath.Text;
    }
}
