using ATRACTool_Reloaded.ModernUI;

namespace ATRACTool_Reloaded;

public partial class FormPreferencesSettings
{
    private void InitializeSettingsHelp()
    {
        void Explain(Control control, string ja, string en, string zh) => SettingsHelp.AddMissing(toolTip_Description, control, ja, en, zh);
        Explain(checkBox_FollowSystemTheme, "Windows の明暗設定に合わせます。オフにすると、下のライト／ダークを選べます。", "Match the Windows theme. Turn this off to choose Light or Dark below.", "跟随 Windows 的浅色或深色设置。关闭后可在下方自行选择。");
        Explain(radioButton_ThemeLight, "システム追従をオフにした場合、明るい背景を使います。OK で適用します。", "Use a light background when system theme matching is off. Apply with OK.", "关闭系统主题跟随后使用浅色背景，点击 OK 应用。");
        Explain(radioButton_ThemeDark, "システム追従をオフにした場合、暗い背景を使います。OK で適用します。", "Use a dark background when system theme matching is off. Apply with OK.", "关闭系统主题跟随后使用深色背景，点击 OK 应用。");
        Explain(textBox_Splashimg, "起動時のスプラッシュ画像の場所です。右のボタンから画像を選択します。", "Path of the startup splash image. Select an image with the button on the right.", "启动画面的图片路径。使用右侧按钮选择图片。");
        Explain(button_Splashimg, "起動時のスプラッシュ画面に使う画像を選択します。", "Choose the image used on the startup splash screen.", "选择启动画面使用的图片。");
        Explain(skipPortableQuestion, "オンでは AEA と対応 OMA を確認なしでプレイリストに開きます。オフでは確認し、拒否すると開きません。WAV／FLAC と DSD の扱いは変わりません。", "Open AEA and supported OMA in the playlist without asking. When off, ask first; declining leaves them unopened. WAV/FLAC and DSD routing is unchanged.", "开启时直接在播放列表中打开 AEA 和受支持的 OMA。关闭时先询问，拒绝则不打开。不改变 WAV/FLAC 和 DSD 的处理方式。");
        Explain(playlistBackground, "プレイリストの背景に画像を使います。OK で保存し、次に開くプレイリストへ適用します。読めない画像は通常の背景に戻ります。", "Use an image behind the playlist. Save with OK; it applies to the next playlist window. Unreadable images fall back to the normal background.", "使用自定义播放列表背景。点击 OK 保存，下次打开播放列表时生效；图片无法读取时使用默认背景。");
        Explain(playlistBackgroundPath, "選択した背景画像の場所です。画像は「選択…」から変更できます。", "Path of the selected background image. Use Select to change it.", "所选背景图片的路径。使用选择按钮更改。");
        Explain(playlistBackgroundBrowse, "JPEG・PNG・BMP の背景画像を選びます。選択時に読み込めることを確認します。", "Choose a JPEG, PNG or BMP background. The image is checked when selected.", "选择 JPEG、PNG 或 BMP 背景图片，选择时检查能否读取。");
        Explain(playlistBackgroundClear, "背景画像の指定を解除します。元の画像ファイルは削除しません。OK で保存します。", "Clear the background setting without deleting the image file. Save with OK.", "清除背景设置，不删除原图片文件。点击 OK 保存。");
        Explain(textBox_Path, "指定した出力先フォルダーの場所です。「参照」から保存先を選択します。", "Location of the chosen output folder. Use Browse to select the destination.", "所选输出文件夹的位置。使用浏览按钮选择保存位置。");
        Explain(comboBox_Fixconvert, "固定変換を有効にした場合に使用する変換先を選びます。自動判定より固定した形式を優先します。", "Choose the conversion target used when fixed conversion is enabled, instead of automatic selection.", "启用固定转换后使用此目标格式，不再自动选择。");
        Explain(checkBox_debug, "調査用のデバッグ機能を有効にします。Debug ビルドでのみ変更でき、通常利用ではオフのままで構いません。", "Enable diagnostic debug features. Available only in Debug builds; leave off for normal use.", "启用诊断用调试功能。仅 Debug 构建可更改，正常使用可保持关闭。");
        Explain(button_OK, "変更した設定を検証して保存し、この画面を閉じます。", "Validate and save the changed settings, then close this window.", "检查并保存更改后的设置，然后关闭窗口。");
        Explain(button_Cancel, "この画面での変更を保存せずに閉じます。", "Close without saving changes made in this window.", "关闭窗口，不保存本次更改。");
        Explain(groupBox_Theme, "アプリのライト／ダーク表示を設定します。Windows に合わせるか、手動で選べます。", "Choose the app appearance: follow Windows or select Light/Dark manually.", "设置应用外观，可跟随 Windows 或手动选择浅色、深色。");
        SettingsHelp.CopyMissing(toolTip_Description, textBox_Path, label_IO_Path);
        SettingsHelp.CopyMissing(toolTip_Description, textBox_suffix, label_IO_SubfolderSuffix);
        SettingsHelp.CopyMissing(toolTip_Description, comboBox_LPCplayback, label_LPC_PlaybackMode);
        SettingsHelp.CopyMissing(toolTip_Description, comboBox_LPCASIODriver, label_LPC_ASIODriver);
        SettingsHelp.CopyMissing(toolTip_Description, comboBox_LPCMultisourcePlaybackmode, label_LPC_MultiplesourcePlaybackmode);
    }
}
