using ATRACTool_Reloaded.Localizable;
using Microsoft.VisualBasic;
using NAudio.Wave;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded
{
    public partial class FormPreferencesSettings : Form
    {
        private static FormPreferencesSettings _formPreferencesSettingsInstance = null!;
        public static FormPreferencesSettings FormPreferencesSettingsInstance
        {
            get
            {
                return _formPreferencesSettingsInstance;
            }
            set
            {
                _formPreferencesSettingsInstance = value;
            }
        }

        public FormPreferencesSettings()
        {
            FirstLoad = true;
            InitializeComponent();
            InitializePlaylistPreferences();
            InitializePresetAndPlaybackSettings();
            InitializeSettingsHelp();
            ModernUI.ModernTheme.Apply(this);

            FormMain.DebugInfo("[FormPreferencesSettings] Initialized.");
        }

        private bool FirstLoad = true, ASIODriverNotFound = true;

        private void FormPreferencesSettings_Load(object sender, EventArgs e)
        {
            try { Config.Load(xmlpath); LoadPreferenceControls(); }
            catch (Exception ex) { ShowPresetError(ex); Close(); }
        }

        private void LoadPreferenceControls()
        {
            FirstLoad = true;
            try
            {
                LoadPlaylistPreferences();
                LoadPlaybackPreferences();
                comboBox_Fixconvert.SelectedIndex = 0;
                // 更新チェック
                checkBox_Checkupdate.Checked = PreferenceBool("Check_Update", true);

                // スムーズサンプル
                bool smooth = PreferenceBool("SmoothSamples", false);
                checkBox_Smoothsamples.Checked = smooth;

                bool latencyControlsEnabled = !smooth;
                label_DSBuffers.Enabled = latencyControlsEnabled;
                label_DSLatency.Enabled = latencyControlsEnabled;
                label_WASAPILatencyS.Enabled = latencyControlsEnabled;
                label_WASAPILatencyE.Enabled = latencyControlsEnabled;
                comboBox_DSBuffers.Enabled = latencyControlsEnabled;
                comboBox_DSLatencys.Enabled = latencyControlsEnabled;
                comboBox_WASAPILatencysS.Enabled = latencyControlsEnabled;
                comboBox_WASAPILatencysE.Enabled = latencyControlsEnabled;

                // ATRAC 再生 / プレビュー警告
                checkBox_EnableATRACPlayback.Checked = PreferenceBool("PlaybackATRAC", false);
                checkBox_EnableNus3BankPlayback.Checked = PreferenceBool("PlaybackNus3Bank", true);

                // スプラッシュ画像
                bool useSplashImage = PreferenceBool("SplashImage", false);
                checkBox_Splashimg.Checked = useSplashImage;
                textBox_Splashimg.Enabled = useSplashImage;
                button_Splashimg.Enabled = useSplashImage;

                if (useSplashImage)
                {
                    string splashPath = PreferenceString("SplashImage_Path", string.Empty);
                    textBox_Splashimg.Text = splashPath;
                }
                else
                {
                    textBox_Splashimg.Text = string.Empty;
                }

                // スプラッシュ非表示 / 高速ATRAC
                checkBox_Hidesplash.Checked = PreferenceBool("HideSplash", false);
                checkBox_FasterATRAC.Checked = PreferenceBool("FasterATRAC", false);

                // 固定変換
                bool fixedConvert = PreferenceBool("FixedConvert", false);
                checkBox_Fixconvert.Checked = fixedConvert;
                comboBox_Fixconvert.Enabled = fixedConvert;

                if (fixedConvert)
                {
                    int convertType = PreferenceInt("ConvertType", 0);
                    if (convertType < 0 || convertType >= comboBox_Fixconvert.Items.Count)
                    {
                        convertType = 0;
                    }
                    comboBox_Fixconvert.SelectedIndex = convertType;
                }

                // WAV 強制変換 / ATRAC エンコードソース
                checkBox_ForceConvertWaveOnly.Checked = PreferenceBool("ForceConvertWaveOnly", false);
                checkBox_ATRACEncodeSource.Checked = PreferenceBool("ATRACEncodeSource", false);
                LoadThemeSettings();

                // 保存先（通常 / 指定フォルダ）
                bool saveIsManual = PreferenceBool("Save_IsManual", false);
                if (saveIsManual)
                {
                    radioButton_spc.Checked = true;
                    radioButton_nml.Checked = false;

                    label_IO_Path.Enabled = true;
                    button_Clear.Enabled = true;
                    button_Browse.Enabled = true;
                    textBox_Path.Enabled = true;
                    checkBox_Subfolder.Enabled = true;

                    string saveFolder = PreferenceString("Save_Isfolder", string.Empty);
                    textBox_Path.Text = string.IsNullOrEmpty(saveFolder) ? null : saveFolder;

                    bool saveIsSubfolder = PreferenceBool("Save_IsSubfolder", false);
                    if (saveIsSubfolder)
                    {
                        label_IO_SubfolderSuffix.Enabled = true;
                        textBox_suffix.Enabled = true;
                        checkBox_Subfolder.Checked = true;

                        string suffix = PreferenceString("Save_Subfolder_Suffix", string.Empty);
                        textBox_suffix.Text = string.IsNullOrEmpty(suffix) ? null : suffix;
                    }
                    else
                    {
                        label_IO_SubfolderSuffix.Enabled = false;
                        textBox_suffix.Text = null;
                        textBox_suffix.Enabled = false;
                        checkBox_Subfolder.Checked = false;
                    }
                }
                else
                {
                    radioButton_spc.Checked = false;
                    radioButton_nml.Checked = true;

                    label_IO_Path.Enabled = false;
                    label_IO_SubfolderSuffix.Enabled = false;
                    button_Clear.Enabled = false;
                    button_Browse.Enabled = false;
                    textBox_Path.Text = null;
                    textBox_Path.Enabled = false;
                    textBox_suffix.Text = null;
                    textBox_suffix.Enabled = false;
                    checkBox_Subfolder.Checked = false;
                    checkBox_Subfolder.Enabled = false;
                }

                // 保存設定その他
                checkBox_IO_SaveSourcesnest.Checked = PreferenceBool("Save_NestFolderSource", false);
                checkBox_SaveDeleteHzSuffix.Checked = PreferenceBool("Save_DeleteHzSuffix", false);
                checkBox_ShowFolder.Checked = PreferenceBool("ShowFolder", true);

                // LPC 再生方法
                int lpcPlaybackMethod = PreferenceInt("LPCPlaybackMethod", 0);
                switch (lpcPlaybackMethod)
                {
                    case 0:
                        comboBox_LPCplayback.SelectedIndex = 0;
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        break;
                    case 1:
                        comboBox_LPCplayback.SelectedIndex = 1;
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        break;
                    case 2:
                        comboBox_LPCplayback.SelectedIndex = 2;
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        break;
                    case 3:
                        comboBox_LPCplayback.SelectedIndex = 3;
                        label_LPC_ASIODriver.Enabled = true;
                        comboBox_LPCASIODriver.Enabled = true;
                        break;
                    default:
                        comboBox_LPCplayback.SelectedIndex = 0;
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        break;
                }

                // ASIO ドライバ名
                string lpcAsioDriver = PreferenceString("LPCUseASIODriver", string.Empty);
                if (string.IsNullOrWhiteSpace(lpcAsioDriver))
                {
                    label_LPC_ASIODriver.Enabled = false;
                    comboBox_LPCASIODriver.Enabled = false;
                }
                else
                {
                    if (ASIODriverNotFound)
                    {
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                    }
                    else
                    {
                        comboBox_LPCASIODriver.SelectedIndex = -1;
                        int count = 0;
                        foreach (var obj in comboBox_LPCASIODriver.Items!)
                        {
                            if (lpcAsioDriver == comboBox_LPCASIODriver.Items[count]!.ToString())
                            {
                                comboBox_LPCASIODriver.SelectedIndex = count;
                                break;
                            }
                            count++;
                        }
                    }
                }

                // マルチストリーム設定
                bool lpcMultiAlwaysWasapiOrAsio = PreferenceBool("LPCMultipleStreamAlwaysWASAPIorASIO", true);
                checkBox_MultisoundDontDS.Checked = lpcMultiAlwaysWasapiOrAsio;

                int lpcMultiPlaybackMethod = PreferenceInt("LPCMultipleStreamPlaybackMethod", 0);
                switch (lpcMultiPlaybackMethod)
                {
                    case 0:
                        comboBox_LPCMultisourcePlaybackmode.SelectedIndex = 0;
                        label_LPC_MultiplesourcePlaybackmode.Enabled = true;
                        comboBox_LPCMultisourcePlaybackmode.Enabled = true;
                        break;
                    case 1:
                        comboBox_LPCMultisourcePlaybackmode.SelectedIndex = 1;
                        label_LPC_MultiplesourcePlaybackmode.Enabled = true;
                        comboBox_LPCMultisourcePlaybackmode.Enabled = true;
                        break;
                    case 2:
                        comboBox_LPCMultisourcePlaybackmode.SelectedIndex = 2;
                        label_LPC_MultiplesourcePlaybackmode.Enabled = true;
                        comboBox_LPCMultisourcePlaybackmode.Enabled = true;
                        break;
                    default:
                        comboBox_LPCMultisourcePlaybackmode.SelectedIndex = 0;
                        label_LPC_MultiplesourcePlaybackmode.Enabled = false;
                        comboBox_LPCMultisourcePlaybackmode.Enabled = false;
                        break;
                }

                // レイテンシ等のコンボボックス（範囲チェック付き）
                int dsBuffers = PreferenceInt("DirectSoundBuffers", 0);
                if (dsBuffers < 0 || dsBuffers >= comboBox_DSBuffers.Items.Count) dsBuffers = 0;
                comboBox_DSBuffers.SelectedIndex = dsBuffers;

                int dsLatency = PreferenceInt("DirectSoundLatency", 0);
                if (dsLatency < 0 || dsLatency >= comboBox_DSLatencys.Items.Count) dsLatency = 0;
                comboBox_DSLatencys.SelectedIndex = dsLatency;

                int wspShared = PreferenceInt("WASAPILatencyShared", 0);
                if (wspShared < 0 || wspShared >= comboBox_WASAPILatencysS.Items.Count) wspShared = 0;
                comboBox_WASAPILatencysS.SelectedIndex = wspShared;

                int wspExclusive = PreferenceInt("WASAPILatencyExclusived", 0);
                if (wspExclusive < 0 || wspExclusive >= comboBox_WASAPILatencysE.Items.Count) wspExclusive = 0;
                comboBox_WASAPILatencysE.SelectedIndex = wspExclusive;

                // デバッグモード
#if DEBUG
                bool DebugMode = PreferenceBool("Debugmode", false);
                checkBox_debug.Checked = DebugMode;
#else
                checkBox_debug.Checked = false;
                checkBox_debug.Enabled = false;
#endif

                FirstLoad = false;
                FormMain.DebugInfo("[FormPreferencesSettings] Loaded.");
            }
            catch (Exception ex)
            {
                FormMain.DebugError($"[FormPreferencesSettings] Load failed. error={ex}");
                throw;
            }
            finally { FirstLoad = false; }
        }

        private void LoadThemeSettings()
        {
            bool followSystem = PreferenceBool("Theme_FollowSystem", true);
            string themeMode = PreferenceString("Theme_Mode", nameof(ModernUI.ModernTheme.AppThemeMode.Light));

            checkBox_FollowSystemTheme.Checked = followSystem;
            radioButton_ThemeDark.Checked = string.Equals(themeMode, nameof(ModernUI.ModernTheme.AppThemeMode.Dark), StringComparison.OrdinalIgnoreCase);
            radioButton_ThemeLight.Checked = !radioButton_ThemeDark.Checked;
            UpdateThemeOptionState();
        }

        private void UpdateThemeOptionState()
        {
            bool useManualTheme = !checkBox_FollowSystemTheme.Checked;
            radioButton_ThemeLight.Enabled = useManualTheme;
            radioButton_ThemeDark.Enabled = useManualTheme;
        }

        private void CheckBox_FollowSystemTheme_CheckedChanged(object sender, EventArgs e)
        {
            UpdateThemeOptionState();
        }

        private void RadioButton_nml_CheckedChanged(object sender, EventArgs e)
        {
            label_IO_Path.Enabled = false;
            label_IO_SubfolderSuffix.Enabled = false;
            button_Clear.Enabled = false;
            button_Browse.Enabled = false;
            textBox_Path.Text = null;
            textBox_Path.Enabled = false;
            textBox_suffix.Text = null;
            textBox_suffix.Enabled = false;
            checkBox_Subfolder.Checked = false;
            checkBox_Subfolder.Enabled = false;
        }

        private void RadioButton_spc_CheckedChanged(object sender, EventArgs e)
        {
            label_IO_Path.Enabled = true;
            button_Clear.Enabled = true;
            button_Browse.Enabled = true;
            textBox_Path.Text = null;
            textBox_Path.Enabled = true;
            checkBox_Subfolder.Enabled = true;
        }

        private void Button_Browse_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog fbd = new()
            {
                Description = Localization.FolderSaveDialogTitle,
                RootFolder = Environment.SpecialFolder.MyDocuments,
                SelectedPath = @"",
            };

            if (fbd.ShowDialog(this) == DialogResult.OK)
            {
                textBox_Path.Text = fbd.SelectedPath;
            }
        }

        private void Button_Clear_Click(object sender, EventArgs e)
        {
            textBox_Path.Text = null;
        }

        private void CheckBox_Subfolder_CheckedChanged(object sender, EventArgs e)
        {
            if (checkBox_Subfolder.Checked != true)
            {
                label_IO_SubfolderSuffix.Enabled = false;
                textBox_suffix.Text = null;
                textBox_suffix.Enabled = false;
            }
            else
            {
                label_IO_SubfolderSuffix.Enabled = true;
                textBox_suffix.Enabled = true;
            }
        }

        private void Button_OK_Click(object sender, EventArgs e)
        {
            if (checkBox_Splashimg.Checked == true && string.IsNullOrEmpty(textBox_Splashimg.Text))
            {
                FormMain.DebugWarn("[FormPreferencesSettings] Save blocked: splash image path is empty.");
                MessageBox.Show(this, Localization.SplashPathErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (radioButton_spc.Checked == true && textBox_Path.Text == "")
            {
                FormMain.DebugWarn("[FormPreferencesSettings] Save blocked: specific path is empty.");
                MessageBox.Show(this, Localization.SpecificPathErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (radioButton_spc.Checked == true && checkBox_Subfolder.Checked == true && textBox_suffix.Text == "")
            {
                FormMain.DebugWarn("[FormPreferencesSettings] Save blocked: subfolder suffix is empty.");
                MessageBox.Show(this, Localization.SpecificSubfolderErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!ValidatePlaylistPreferences()) return;
            FormMain.DebugInfo("[FormPreferencesSettings] Save started.");
            string oldsplashimgpath = Config.Entry["SplashImage_Path"].Value;
            bool wasDark = ModernUI.ModernTheme.IsDarkMode;


            try
            {
                ConfigEntry candidate = CapturePreferenceValues();
                if (pendingPreset is not null) candidate = SettingsPresets.Merge(candidate, SettingsPresets.Values(candidate));
                SettingsPresets.Commit(candidate, xmlpath, pendingPreset is not null);
            }
            catch (Exception ex)
            {
                ShowPresetError(ex);
                return;
            }
            if (ModernUI.ModernTheme.IsDarkMode != wasDark)
                ModernUI.ModernTheme.RefreshOpenWindows();
            FormMain.DebugInfo("[FormPreferencesSettings] Save completed.");

            if (checkBox_Splashimg.Checked == true && !string.IsNullOrEmpty(textBox_Splashimg.Text) && oldsplashimgpath != textBox_Splashimg.Text)
            {
                MessageBox.Show(this, Localization.CustomSplashCaption, Localization.MSGBoxSuccessCaption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            Close();
        }

        private ConfigEntry CapturePreferenceValues()
        {
            ConfigEntry candidate = SettingsPresets.Clone(pendingPreset ?? Config.Entry);
            if (checkBox_Checkupdate.Checked != true)
            {
                candidate["Check_Update"].Value = "false";
            }
            else
            {
                candidate["Check_Update"].Value = "true";
            }

            if (checkBox_Smoothsamples.Checked != true)
            {
                candidate["SmoothSamples"].Value = "false";
            }
            else
            {
                candidate["SmoothSamples"].Value = "true";
            }

            if (checkBox_EnableATRACPlayback.Checked != true)
            {
                candidate["PlaybackATRAC"].Value = "false";
            }
            else
            {
                candidate["PlaybackATRAC"].Value = "true";
            }


            if (checkBox_EnableNus3BankPlayback.Checked != true)
            {
                candidate["PlaybackNus3Bank"].Value = "false";
            }
            else
            {
                candidate["PlaybackNus3Bank"].Value = "true";
            }

            if (checkBox_Splashimg.Checked != true)
            {
                candidate["SplashImage"].Value = "false";
                candidate["SplashImage_Path"].Value = "";
            }
            else
            {
                candidate["SplashImage"].Value = "true";
                candidate["SplashImage_Path"].Value = textBox_Splashimg.Text;
            }

            if (checkBox_debug.Checked != true)
            {
                candidate["Debugmode"].Value = "false";
            }
            else
            {
#if DEBUG
                candidate["Debugmode"].Value = "true";
#else
                candidate["Debugmode"].Value = "false";
#endif
            }

            if (checkBox_Hidesplash.Checked != true)
            {
                candidate["HideSplash"].Value = "false";
            }
            else
            {
                candidate["HideSplash"].Value = "true";
            }

            if (checkBox_FasterATRAC.Checked != true)
            {
                candidate["FasterATRAC"].Value = "false";
            }
            else
            {
                candidate["FasterATRAC"].Value = "true";
            }

            if (checkBox_Fixconvert.Checked != true)
            {
                candidate["FixedConvert"].Value = "false";
                candidate["ConvertType"].Value = "";
            }
            else
            {
                candidate["FixedConvert"].Value = "true";
                candidate["ConvertType"].Value = comboBox_Fixconvert.SelectedIndex.ToString();
            }

            if (checkBox_ForceConvertWaveOnly.Checked != true)
            {
                candidate["ForceConvertWaveOnly"].Value = "false";
            }
            else
            {
                candidate["ForceConvertWaveOnly"].Value = "true";
            }

            if (checkBox_ATRACEncodeSource.Checked != true)
            {
                candidate["ATRACEncodeSource"].Value = "false";
            }
            else
            {
                candidate["ATRACEncodeSource"].Value = "true";
            }

            candidate["Theme_FollowSystem"].Value = checkBox_FollowSystemTheme.Checked ? "true" : "false";
            candidate["Theme_Mode"].Value = radioButton_ThemeDark.Checked
                ? nameof(ModernUI.ModernTheme.AppThemeMode.Dark)
                : nameof(ModernUI.ModernTheme.AppThemeMode.Light);

            if (radioButton_nml.Checked != true)
            {
                candidate["Save_IsManual"].Value = "true";
            }
            else
            {
                candidate["Save_IsManual"].Value = "false";
            }

            if (checkBox_Subfolder.Checked != true)
            {
                candidate["Save_IsSubfolder"].Value = "false";
            }
            else
            {
                candidate["Save_IsSubfolder"].Value = "true";
            }

            if (textBox_Path.Text != "")
            {
                candidate["Save_Isfolder"].Value = textBox_Path.Text;
            }
            else
            {
                candidate["Save_Isfolder"].Value = "";
            }

            if (textBox_suffix.Text != "")
            {
                candidate["Save_Subfolder_Suffix"].Value = textBox_suffix.Text;
            }
            else
            {
                candidate["Save_Subfolder_Suffix"].Value = "";
            }

            if (checkBox_IO_SaveSourcesnest.Checked)
            {
                candidate["Save_NestFolderSource"].Value = "true";
            }
            else
            {
                candidate["Save_NestFolderSource"].Value = "false";
            }

            if (checkBox_SaveDeleteHzSuffix.Checked)
            {
                candidate["Save_DeleteHzSuffix"].Value = "true";
            }
            else
            {
                candidate["Save_DeleteHzSuffix"].Value = "false";
            }

            if (checkBox_ShowFolder.Checked != true)
            {
                candidate["ShowFolder"].Value = "false";
            }
            else
            {
                candidate["ShowFolder"].Value = "true";
            }

            candidate["LPCPlaybackMethod"].Value = comboBox_LPCplayback.SelectedIndex.ToString();

            if (comboBox_LPCASIODriver.SelectedIndex >= 0)
            {
                candidate["LPCUseASIODriver"].Value = comboBox_LPCASIODriver.Items[comboBox_LPCASIODriver.SelectedIndex]?.ToString()!;
            }
            else
            {
                candidate["LPCUseASIODriver"].Value = PreferenceString("LPCUseASIODriver");
            }

            if (checkBox_MultisoundDontDS.Checked)
            {
                candidate["LPCMultipleStreamAlwaysWASAPIorASIO"].Value = "true";
                candidate["LPCMultipleStreamPlaybackMethod"].Value = comboBox_LPCMultisourcePlaybackmode.SelectedIndex.ToString();
            }
            else
            {
                candidate["LPCMultipleStreamAlwaysWASAPIorASIO"].Value = "false";
                candidate["LPCMultipleStreamPlaybackMethod"].Value = "65535";
            }

            if (!checkBox_Smoothsamples.Checked)
            {
                candidate["DirectSoundBuffers"].Value = comboBox_DSBuffers.SelectedIndex.ToString();
                candidate["DirectSoundBuffersValue"].Value = comboBox_DSBuffers.Text;
                candidate["DirectSoundLatency"].Value = comboBox_DSLatencys.SelectedIndex.ToString();
                candidate["DirectSoundLatencyValue"].Value = comboBox_DSLatencys.Text;
                candidate["WASAPILatencyShared"].Value = comboBox_WASAPILatencysS.SelectedIndex.ToString();
                candidate["WASAPILatencySharedValue"].Value = comboBox_WASAPILatencysS.Text;
                candidate["WASAPILatencyExclusived"].Value = comboBox_WASAPILatencysE.SelectedIndex.ToString();
                candidate["WASAPILatencyExclusivedValue"].Value = comboBox_WASAPILatencysE.Text;
            }

            WritePlaylistPreferences(candidate);
            SavePlaybackPreferences(candidate);

            return candidate;
        }

        private void Button_Cancel_Click(object sender, EventArgs e)
        {
            FormMain.DebugWarn("[FormPreferencesSettings] Cancelled.");
            Close();
        }

        private void CheckBox_Checkupdate_CheckedChanged(object sender, EventArgs e)
        {
            if (!checkBox_Checkupdate.Checked)
            {
                checkBox_Checkupdate.Checked = false;
            }
            else
            {
                checkBox_Checkupdate.Checked = true;
            }
        }

        private void CheckBox_Splashimg_CheckedChanged(object sender, EventArgs e)
        {
            if (!checkBox_Splashimg.Checked)
            {
                checkBox_Splashimg.Checked = false;
                textBox_Splashimg.Text = string.Empty;
                textBox_Splashimg.Enabled = false;
                button_Splashimg.Enabled = false;
            }
            else
            {
                checkBox_Splashimg.Checked = true;
                textBox_Splashimg.Text = string.Empty;
                textBox_Splashimg.Enabled = true;
                button_Splashimg.Enabled = true;
            }
        }

        private void Button_Splashimg_Click(object sender, EventArgs e)
        {
            using OpenFileDialog ofd = new()
            {
                Filter = "All Supported Files (*.jpg, *.png, *.bmp)|*.jpg;*.png;*.bmp",
            };

            if (ofd.ShowDialog(this) != DialogResult.OK)
            {
                FormMain.DebugInfo("[FormPreferencesSettings] Custom splash image selection cancelled.");
                return;
            }

            try
            {
                using var img = Image.FromFile(ofd.FileName);
                textBox_Splashimg.Text = ofd.FileName;
                FormMain.DebugInfo($"[FormPreferencesSettings] Custom splash image selected. path={ofd.FileName}, size={img.Width}x{img.Height}");
            }
            catch (Exception ex)
            {
                textBox_Splashimg.Text = string.Empty;
                FormMain.DebugError($"[FormPreferencesSettings] Custom splash image could not be loaded. path={ofd.FileName}, error={ex.Message}");
                MessageBox.Show(this, Localization.CustomSplashSizeErrorCaption, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CheckBox_Fixconvert_CheckedChanged(object sender, EventArgs e)
        {
            if (!checkBox_Fixconvert.Checked)
            {
                checkBox_Fixconvert.Checked = false;
                comboBox_Fixconvert.Enabled = false;
            }
            else
            {
                checkBox_Fixconvert.Checked = true;
                comboBox_Fixconvert.Enabled = true;
                comboBox_Fixconvert.SelectedIndex = 0;
            }
        }

        private void ComboBox_Fixconvert_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (comboBox_Fixconvert.SelectedIndex)
            {
                default:
                    break;
            }
        }

        private void ComboBox_LPCplayback_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (comboBox_LPCplayback.SelectedIndex)
            {
                case 0:
                    if (comboBox_LPCMultisourcePlaybackmode.SelectedIndex != 2)
                    {
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Items.Clear();
                    }
                    break;
                case 1:
                    if (comboBox_LPCMultisourcePlaybackmode.SelectedIndex != 2)
                    {
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Items.Clear();
                    }
                    break;
                case 2:
                    if (comboBox_LPCMultisourcePlaybackmode.SelectedIndex != 2)
                    {
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Items.Clear();
                    }
                    break;
                case 3:
                    {
                        if (comboBox_LPCMultisourcePlaybackmode.SelectedIndex != 2)
                        {
                            if (!FirstLoad)
                            {
                                MessageBox.Show(Localization.ASIOWarningCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                            GetandSetASIODrivers();
                        }

                        break;
                    }
                default:
                    label_LPC_ASIODriver.Enabled = false;
                    comboBox_LPCASIODriver.Enabled = false;
                    comboBox_LPCASIODriver.Items.Clear();
                    break;
            }
        }

        private void CheckBox_MultisoundDontDS_CheckedChanged(object sender, EventArgs e)
        {
            if (checkBox_MultisoundDontDS.Checked)
            {
                label_LPC_MultiplesourcePlaybackmode.Enabled = true;
                comboBox_LPCMultisourcePlaybackmode.Enabled = true;
            }
            else
            {
                label_LPC_MultiplesourcePlaybackmode.Enabled = false;
                comboBox_LPCMultisourcePlaybackmode.Enabled = false;
            }
        }

        private void ComboBox_LPCMultisourcePlaybackmode_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (comboBox_LPCMultisourcePlaybackmode.SelectedIndex)
            {
                case 0:
                    if (comboBox_LPCASIODriver.Enabled && comboBox_LPCplayback.SelectedIndex != 3)
                    {
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Items.Clear();
                    }
                    break;
                case 1:
                    if (comboBox_LPCASIODriver.Enabled && comboBox_LPCplayback.SelectedIndex != 3)
                    {
                        label_LPC_ASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Enabled = false;
                        comboBox_LPCASIODriver.Items.Clear();
                    }
                    break;
                case 2:
                    if (!comboBox_LPCASIODriver.Enabled && comboBox_LPCplayback.SelectedIndex != 3)
                    {
                        if (!FirstLoad)
                        {
                            MessageBox.Show(Localization.ASIOWarningCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        GetandSetASIODrivers();
                    }
                    break;
                default:
                    break;
            }
        }

        private void CheckBox_Smoothsamples_CheckedChanged(object sender, EventArgs e)
        {
            if (checkBox_Smoothsamples.Checked)
            {
                label_DSBuffers.Enabled = false;
                label_DSLatency.Enabled = false;
                label_WASAPILatencyS.Enabled = false;
                label_WASAPILatencyE.Enabled = false;
                comboBox_DSBuffers.Enabled = false;
                comboBox_DSLatencys.Enabled = false;
                comboBox_WASAPILatencysS.Enabled = false;
                comboBox_WASAPILatencysE.Enabled = false;
            }
            else
            {
                label_DSBuffers.Enabled = true;
                label_DSLatency.Enabled = true;
                label_WASAPILatencyS.Enabled = true;
                label_WASAPILatencyE.Enabled = true;
                comboBox_DSBuffers.Enabled = true;
                comboBox_DSLatencys.Enabled = true;
                comboBox_WASAPILatencysS.Enabled = true;
                comboBox_WASAPILatencysE.Enabled = true;
            }
        }

        private void GetandSetASIODrivers()
        {
            label_LPC_ASIODriver.Enabled = true;
            comboBox_LPCASIODriver.Enabled = true;

            comboBox_LPCASIODriver.Items.Clear();
            string[] DriverList;
            try { DriverList = AsioOut.GetDriverNames(); }
            catch (Exception ex) { FormMain.DebugWarn("[ASIO enumeration] " + ex.Message); DriverList = []; }
            foreach (string s in DriverList)
            {
                if (string.IsNullOrWhiteSpace(s))
                {
                    continue;
                }
                else
                {
                    comboBox_LPCASIODriver.Items.Add(s);
                }
            }

            if (comboBox_LPCASIODriver.Items.Count == 0)
            {
                if (!FirstLoad) MessageBox.Show(Localization.ASIODriverNotFoundCaption, Localization.MSGBoxWarningCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                ASIODriverNotFound = true;
                label_LPC_ASIODriver.Enabled = false;
                comboBox_LPCASIODriver.Enabled = false;
            }
            else
            {
                ASIODriverNotFound = false;
                comboBox_LPCASIODriver.SelectedIndex = 0;
            }
        }

        private void FormPreferencesSettings_FormClosed(object sender, FormClosedEventArgs e)
        {
            FormMain.DebugInfo("[FormPreferencesSettings] Closed.");
        }

        private void CheckBox_debug_CheckedChanged(object sender, EventArgs e)
        {
            DialogResult dr;
            if (!FirstLoad && checkBox_debug.Checked)
            {
                dr = MessageBox.Show(Localization.DebugModeEnableConfirm, Localization.MSGBoxWarningCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    try
                    {
#if DEBUG
                        Config.Entry["Debugmode"].Value = "true";
#else
                        Config.Entry["Debugmode"].Value = "false";
#endif
                        Config.Save(xmlpath);
                        FormMain.DebugInfo("[FormPreferencesSettings] Debug mode enabled. Restart requested.");
                        Program.RestartCurrentApplication();
                    }
                    catch (Exception ex)
                    {
                        FormMain.DebugError($"[FormPreferencesSettings] Failed to restart after enabling debug mode. error={ex}");
                        MessageBox.Show(this, ex.Message, Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                else
                {
                    FormMain.DebugWarn("[FormPreferencesSettings] Debug mode restart declined.");
                }
            }
        }
    }
}
