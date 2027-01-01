using ATRACTool_Reloaded.ModernUI;

namespace ATRACTool_Reloaded;

public partial class FormSettings
{
    private void InitializeSettingsHelp()
    {
        void Explain(Control control, string ja, string en, string zh) => SettingsHelp.AddMissing(toolTip_info, control, ja, en, zh);
        Explain(button_at9_looplist, "ATRAC9 のループ一覧ファイルを選択します。ループ一覧の設定を有効にして使用します。", "Select an ATRAC9 loop-list file. Enable the loop-list option to use it.", "选择 ATRAC9 循环列表文件；启用循环列表选项后使用。");
        Explain(textBox_at9_looplist, "ATRAC9 へ渡すループ一覧ファイルの場所です。右のボタンから選択できます。", "Path of the loop-list file passed to ATRAC9. Select it with the button on the right.", "传给 ATRAC9 的循环列表文件路径。可使用右侧按钮选择。");
        Explain(checkBox_LFE, "ATRAC9 の超低域カット指定（-slc）を追加します。音の低域処理を変更する上級者向け設定です。", "Add the ATRAC9 super-low-cut option (-slc). This advanced option changes low-frequency processing.", "添加 ATRAC9 超低频截止选项（-slc），属于改变低频处理的高级设置。");
        Explain(checkBox_wband, "ATRAC9 のワイドバンド指定（-wband）を追加します。対象機器の仕様に合わせて使用してください。", "Add the ATRAC9 wide-band option (-wband). Use according to the target device requirements.", "添加 ATRAC9 宽带选项（-wband），请根据目标设备的要求使用。");
        Explain(checkBox_bex, "ATRAC9 の帯域拡張指定（-bex）を追加します。必要な場合にだけ有効にしてください。", "Add the ATRAC9 band-extension option (-bex). Enable only when needed.", "添加 ATRAC9 频带扩展选项（-bex），仅在需要时启用。");
        Explain(checkBox_at9_advanced, "ATRAC9 の追加パラメーターを編集します。音質や互換性に影響するため、通常は既定のまま使用してください。", "Enable editing of advanced ATRAC9 parameters. They can affect audio and compatibility; normally keep the defaults.", "允许编辑 ATRAC9 高级参数，可能影响音质与兼容性，通常应保留默认设置。");
        Explain(checkBox_at9_enctype, "ATRAC9 の gradmode を手動指定します。下のエンコード方法で値を選びます。", "Override ATRAC9 gradmode. Select the value in Encoding method below.", "手动指定 ATRAC9 gradmode，在下方编码方法中选择值。");
        Explain(comboBox_at9_enctype, "ATRAC9 の -gradmode に渡す 0～4 の値を選びます。手動指定を有効にした場合に使います。", "Choose the ATRAC9 -gradmode value (0–4), used when its override is enabled.", "选择 ATRAC9 -gradmode 值（0～4），仅在启用手动指定后使用。");
        Explain(checkBox_at9_advband, "ATRAC9 の使用バンド数と開始バンドを手動で指定します。対応する音源・機器の仕様を確認してください。", "Override the ATRAC9 band count and start band. Check the source and target device requirements.", "手动指定 ATRAC9 使用的频带数和起始频带，请确认音源与目标设备的要求。");
        Explain(comboBox_at9_useband, "ATRAC9 の -nbands に渡す使用バンド数を選びます。高度なバンド設定が有効な場合に使います。", "Choose the band count passed as ATRAC9 -nbands when advanced band settings are enabled.", "启用高级频带设置后，选择传给 ATRAC9 -nbands 的频带数。");
        Explain(comboBox_at9_startband, "ATRAC9 の -isband に渡す開始バンドを選びます。高度なバンド設定が有効な場合に使います。", "Choose the start-band value passed as ATRAC9 -isband when advanced band settings are enabled.", "启用高级频带设置后，选择传给 ATRAC9 -isband 的起始频带值。");
        Explain(checkBox_at9_dualenc, "ATRAC9 のデュアルエンコード指定（-dual）を追加します。用途を確認したうえで変更してください。", "Add the ATRAC9 dual-encode option (-dual). Change only when required by your workflow.", "添加 ATRAC9 双重编码选项（-dual），请确认用途后再更改。");
        Explain(checkBox_at9_supframe, "ATRAC9 のスーパーフレームをオン／オフ指定します。対象機器で対応する設定を選んでください。", "Set ATRAC9 super-frame encoding on or off. Use a setting supported by the target device.", "指定 ATRAC9 超级帧编码的开启或关闭，请选择目标设备支持的设置。");
        Explain(comboBox_Jacketmode, "ジャケットの保持方法を選びます。Delete はジャケット情報を削除する指定です。", "Choose how to handle jacket metadata. Delete requests removal of jacket information.", "选择封面信息的处理方式；Delete 表示删除封面信息。");
        Explain(comboBox_Linermode, "ライナーノーツの保持方法を選びます。Delete は該当情報を削除する指定です。", "Choose how to handle liner notes. Delete requests removal of this information.", "选择说明文字的处理方式；Delete 表示删除此信息。");
        Explain(comboBox_Lyricsmode, "歌詞の保持方法を選びます。Delete は歌詞情報を削除する指定です。", "Choose how to handle lyrics. Delete requests removal of lyric information.", "选择歌词的处理方式；Delete 表示删除歌词信息。");
        Explain(button_Linerpath, "楽曲情報に使用するライナーノーツのファイルを選びます。", "Choose the liner-notes file to use for song metadata.", "选择用于歌曲信息的说明文字文件。");
        Explain(button_Lyricspath, "楽曲情報に使用する歌詞ファイルまたは画像を選びます。", "Choose the lyrics file or image to use for song metadata.", "选择用于歌曲信息的歌词文件或图片。");
        Explain(button_Jacketpath, "楽曲情報に使用するジャケット画像を選びます。", "Choose the jacket image to use for song metadata.", "选择用于歌曲信息的封面图片。");
        Explain(pictureBox_Jacket, "選択したジャケット画像のプレビューです。参照ボタンから画像を変更します。", "Preview of the selected jacket image. Use Browse to change it.", "所选封面图片的预览。使用浏览按钮更换图片。");
        Explain(textBox_Bitrates, "Walkman 変換のビットレート指定です。空欄または -1 は変換ツールの既定値を使います。", "Bitrate for Walkman conversion. Empty or -1 uses the conversion tool default.", "Walkman 转换的比特率。留空或 -1 使用转换工具默认值。");
        Explain(textBox_Duration, "楽曲の長さの情報を traconv の --Duration に渡します。空欄では指定しません。", "Pass duration metadata as traconv --Duration. Empty omits it.", "通过 traconv --Duration 传递时长信息。留空则不指定。");
        Explain(textBox_MilliSecond, "楽曲の時間情報を traconv の --MilliSecond に渡します。空欄では指定しません。", "Pass time metadata as traconv --MilliSecond. Leave empty to omit it.", "通过 traconv --MilliSecond 传递时间信息，留空则不指定。");
        Explain(textBox_TrackNumber, "アルバム内の曲番号を設定します。空欄では曲番号の引数を追加しません。", "Set the track number within the album. Empty omits the track-number argument.", "设置歌曲在专辑中的编号，留空则不添加此参数。");
        Explain(textBox_TotalTracks, "アルバムの総曲数を設定します。現在の変換ファイル数ではありません。", "Set the total number of tracks in the album, not the number of files in this conversion.", "设置专辑的总曲数，不是本次转换的文件数量。");
        Explain(dateTimePicker_Release, "楽曲情報に記録するリリース日を設定します。", "Set the release date in song metadata.", "设置歌曲信息中的发行日期。");
        Explain(dateTimePicker_Import, "楽曲情報に記録する取り込み日を設定します。", "Set the import date recorded in song metadata.", "设置歌曲信息中记录的导入日期。");
        Explain(checkBox_everyFormats, "変換時に形式を毎回選択します。オフではこの画面で指定した形式を使います。", "Choose a format for each conversion. When off, use the format specified here.", "每次转换时选择格式；关闭后使用此处指定的格式。");
        Explain(comboBox_DecodeFormats, "Walkman 音声をデコードするときの出力形式を選びます。", "Choose the output format when decoding Walkman audio.", "选择解码 Walkman 音频时的输出格式。");
        Explain(comboBox_OutputFormats, "Walkman 用 ATRAC 音声の出力形式・コンテナーを選びます。対象機器で使える形式を指定してください。", "Choose the output format/container for Walkman ATRAC audio. Use one supported by the target device.", "选择 Walkman ATRAC 音频的输出格式或容器，请选择目标设备支持的格式。");
        Explain(radioButton_each, "変換時に楽曲情報の入力画面を開き、曲ごとに情報を指定します。", "Open the song-information dialog during conversion to enter metadata for each song.", "转换时打开歌曲信息窗口，分别输入各曲目的信息。");
        Explain(radioButton_specified, "この画面の楽曲情報を変換に使用します。複数曲にも同じ指定が使われる点に注意してください。", "Use the metadata specified here for conversion. The same values may be applied to multiple songs.", "转换时使用此处指定的歌曲信息，多个曲目可能应用同一组信息。");
        Explain(textBox_cmd_walkman, "現在の Walkman 設定から組み立てたコマンドラインを確認します。入出力の変数は実行時のファイルに置き換わります。", "Review the command generated from the current Walkman settings. Input/output placeholders are replaced at execution.", "查看由当前 Walkman 设置生成的命令行，输入与输出占位符会在执行时替换为文件。");
        Explain(button_OK, "設定内容を検証して保存し、この画面を閉じます。", "Validate and save the settings, then close this window.", "检查并保存设置，然后关闭窗口。");
        Explain(button_Cancel, "この画面での変更を保存せずに閉じます。", "Close without saving changes made in this window.", "关闭窗口，不保存本次更改。");
        Explain(textBox_Title, "楽曲情報の曲名を設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata title. Leave empty to omit this argument.", "设置歌曲信息中的标题，留空则不添加此参数。");
        Explain(textBox_Subtitle, "楽曲情報のサブタイトルを設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata subtitle. Leave empty to omit this argument.", "设置歌曲信息中的副标题，留空则不添加此参数。");
        Explain(textBox_Artist, "楽曲情報のアーティスト名を設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata artist. Leave empty to omit this argument.", "设置歌曲信息中的艺术家，留空则不添加此参数。");
        Explain(textBox_Album, "楽曲情報のアルバム名を設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata album. Leave empty to omit this argument.", "设置歌曲信息中的专辑，留空则不添加此参数。");
        Explain(textBox_AlbumArtist, "楽曲情報のアルバムアーティスト名を設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata album artist. Leave empty to omit this argument.", "设置歌曲信息中的专辑艺术家，留空则不添加此参数。");
        Explain(textBox_Genre, "楽曲情報のジャンルを設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata genre. Leave empty to omit this argument.", "设置歌曲信息中的流派，留空则不添加此参数。");
        Explain(textBox_Composer, "楽曲情報の作曲者を設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata composer. Leave empty to omit this argument.", "设置歌曲信息中的作曲者，留空则不添加此参数。");
        Explain(textBox_Lyricist, "楽曲情報の作詞者を設定します。空欄ではこの情報の引数を追加しません。", "Set the song metadata lyricist. Leave empty to omit this argument.", "设置歌曲信息中的作词者，留空则不添加此参数。");
        Explain(textBox_SortTitle, "曲名の並べ替え用表記を設定します。表示名とは別の情報です。", "Set the sorting value for title, separately from its displayed name.", "设置标题的排序用文字，与显示名称分开。");
        Explain(textBox_SortSubtitle, "サブタイトルの並べ替え用表記を設定します。表示名とは別の情報です。", "Set the sorting value for subtitle, separately from its displayed name.", "设置副标题的排序用文字，与显示名称分开。");
        Explain(textBox_SortArtist, "アーティストの並べ替え用表記を設定します。表示名とは別の情報です。", "Set the sorting value for artist, separately from its displayed name.", "设置艺术家的排序用文字，与显示名称分开。");
        Explain(textBox_SortAlbum, "アルバムの並べ替え用表記を設定します。表示名とは別の情報です。", "Set the sorting value for album, separately from its displayed name.", "设置专辑的排序用文字，与显示名称分开。");
        Explain(textBox_SortAlbumArtist, "アルバムアーティストの並べ替え用表記を設定します。表示名とは別の情報です。", "Set the sorting value for album artist, separately from its displayed name.", "设置专辑艺术家的排序用文字，与显示名称分开。");
        Explain(atracdencEnabled, "追加オプションを変換に適用します。既定はオフで、オフの間は従来の引数を維持します。", "Apply extra options to conversion. Off by default; while off, the original arguments are preserved.", "将附加选项应用于转换，默认关闭。关闭时保留原有参数。");
        Explain(atracdencManual, "コマンド欄を直接編集します。オンではコマンドの追加引数がチェック項目より優先され、保存時と実行前に検証されます。", "Edit commands directly. While on, command options take priority over checkboxes and are validated before saving and execution.", "直接编辑命令。开启时命令中的附加参数优先于复选项，并在保存和执行前验证。");
        foreach (var page in atracdencPages.Values) page.AddHelp(toolTip_info);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_at9_enctype, label_at9_enctype);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_at9_startband, label_at9_startband);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_at9_useband, label_at9_useband);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_Jacketmode, label17);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_Linermode, label15);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_Lyricsmode, label13);
        SettingsHelp.CopyMissing(toolTip_info, button_Linerpath, label14, label_Linerpath);
        SettingsHelp.CopyMissing(toolTip_info, button_Lyricspath, label12, label_Lyricspath);
        SettingsHelp.CopyMissing(toolTip_info, button_Jacketpath, label16, label_Jacketpath);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Bitrates, label11, label32);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Duration, label35);
        SettingsHelp.CopyMissing(toolTip_info, textBox_MilliSecond, label36);
        SettingsHelp.CopyMissing(toolTip_info, textBox_TrackNumber, label31, label37);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Title, label18);
        SettingsHelp.CopyMissing(toolTip_info, textBox_SortTitle, label19);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Subtitle, label20);
        SettingsHelp.CopyMissing(toolTip_info, textBox_SortSubtitle, label21);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Artist, label22);
        SettingsHelp.CopyMissing(toolTip_info, textBox_SortArtist, label23);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Album, label24);
        SettingsHelp.CopyMissing(toolTip_info, textBox_SortAlbum, label25);
        SettingsHelp.CopyMissing(toolTip_info, textBox_AlbumArtist, label26);
        SettingsHelp.CopyMissing(toolTip_info, textBox_SortAlbumArtist, label27);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Genre, label28);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Composer, label29);
        SettingsHelp.CopyMissing(toolTip_info, textBox_Lyricist, label30);
        SettingsHelp.CopyMissing(toolTip_info, dateTimePicker_Release, label33);
        SettingsHelp.CopyMissing(toolTip_info, dateTimePicker_Import, label34);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_DecodeFormats, label_Decodeformat);
        SettingsHelp.CopyMissing(toolTip_info, comboBox_OutputFormats, label_Outputformat);
        SettingsHelp.CopyMissing(toolTip_info, textBox_cmd_walkman, label8);
        SettingsHelp.CopyMissing(toolTip_info, checkBox_at9_advanced, groupBox_at9_advanced);
    }

    private sealed partial class AtracdencPage
    {
        internal void AddHelp(ToolTip tips)
        {
            void Explain(Control control, string ja, string en, string zh) => SettingsHelp.AddMissing(tips, control, ja, en, zh);
            Explain(bfu, "ATRAC1 の BFU 数を 1～8 に固定します。自動割り当てを変えるため、通常は無効のままにしてください。", "Fix the ATRAC1 BFU count to 1–8, overriding automatic allocation. Normally leave disabled.", "将 ATRAC1 的 BFU 数固定为 1～8，改变自动分配方式，通常保持关闭。");
            Explain(bfuValue, "固定する BFU 数です（1～8）。固定オプションが有効な場合のみ使用します。", "BFU count (1–8), used only when the fixed-count option is enabled.", "固定的 BFU 数（1～8），仅在启用固定数量时使用。");
            Explain(fast, "ATRAC1 の BFU 探索を高速化します。固定 BFU 数とは同時に指定できません。", "Use fast ATRAC1 BFU search. Cannot be combined with a fixed BFU count.", "使用快速 ATRAC1 BFU 搜索，不能与固定 BFU 数同时使用。");
            Explain(transient, "ATRAC1 のトランジェント自動検出を無効にし、指定した帯域の窓を固定します。通常は無効にしてください。", "Disable ATRAC1 transient detection and force window choices for selected bands. Normally leave disabled.", "关闭 ATRAC1 瞬态自动检测并固定指定频带的窗口，通常应保持关闭。");
            Explain(transientValue, "1=低域、2=中域、4=高域の短い窓を選ぶ合計値です（0～7）。0 は全帯域で長い窓を使います。", "Mask 0–7: add 1=low, 2=middle, 4=high for short windows. Zero uses long windows for all bands.", "掩码 0～7：1=低频、2=中频、4=高频使用短窗，按需要相加。0 对所有频带使用长窗。");
            Explain(gha, "ATRAC3plus の診断用 GHA マスクを指定します。通常の音質調整ではなく、値により音が欠けたり無音になったりします。", "Set the ATRAC3plus diagnostic GHA mask. This is not a normal quality control; values can remove audio components or produce silence.", "设置 ATRAC3plus 诊断用 GHA 掩码。这不是普通音质调节，可能导致声音缺失或静音。");
            Explain(ghaValue, "診断マスクの合計値です。1=入力、2=トーン、4=残差。7 が通常相当で、0～6 は診断用です。", "Diagnostic mask: 1=input, 2=tones, 4=residual. Seven is normal-equivalent; 0–6 are diagnostic settings.", "诊断掩码：1=输入、2=音调、4=残差。7 相当于正常处理，0～6 用于诊断。");
            Explain(quiet, "atracdenc の標準出力を抑えます。詳細なツールログが減るため、問題調査時は無効にしてください。", "Suppress atracdenc standard output. Disable for troubleshooting so detailed tool logs remain available.", "抑制 atracdenc 标准输出。排查问题时请关闭，以保留详细工具日志。");
            Explain(command, "追加オプションと直接編集を有効にすると編集できます。先頭のモード・$InFile・$OutFile は固定です。長い文章は欄内をスクロールし、端ではタブをスクロールします。", "Editable when extra options and direct editing are enabled. The mode, $InFile and $OutFile prefix is fixed. Wheel scrolls long text first, then the tab at text edges.", "启用附加选项和直接编辑后可修改。开头的模式、$InFile 和 $OutFile 固定不变。滚轮先滚动长文本，到达边缘后滚动标签页。");
        }
    }
}
