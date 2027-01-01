using static ATRACTool_Reloaded.Common;
using ATRACTool_Reloaded.ModernUI;

namespace ATRACTool_Reloaded;

public partial class FormSettings
{
    private readonly CheckBox atracdencEnabled = new() { Text = "上級者向けの追加オプションを有効にする", AutoSize = true };
    private readonly CheckBox atracdencManual = new() { Text = "コマンドラインを直接編集する（チェック中はコマンドを優先）", AutoSize = true };
    private readonly Dictionary<AtracdencMode, AtracdencPage> atracdencPages = [];

    private void InitializeAtracdencTab()
    {
        var tab = new TabPage("atracdenc");
        var flow = SettingsLayout.Column();
        flow.Name = "atracdencLayout";
        // Bottom padding is part of the scrolling content, so the entire reset
        // button plus a safe gutter remains reachable at the scroll limit.
        flow.Padding = new Padding(12, 12, 12, 20);
        SettingsLayout.Add(flow, new Label { Text = "atracdenc 0.2.3 / 上級者向け\n未指定の項目は従来の動作を保持します。音質・互換性に影響するため、用途を理解したうえで変更してください。", AutoSize = true, Margin = new Padding(0,0,0,12) });
        SettingsLayout.Add(flow, atracdencEnabled); SettingsLayout.Add(flow, atracdencManual);
        foreach (var mode in Enum.GetValues<AtracdencMode>())
        {
            var page = new AtracdencPage(mode);
            atracdencPages.Add(mode, page); SettingsLayout.Add(flow, page);
        }
        SettingsLayout.Add(flow, new Label { Text = "LP2 / LP4 は従来の ATRAC3 ツールを使用します。ATRAC3 専用の --bitrate / --nogaincontrol はこのタブの対象外です。\n入力・出力・モードは固定です。手動編集では追加オプションを末尾に記述します。未対応・重複・競合する引数は保存時と実行前に拒否します。", AutoSize = true });
        var reset = new Button { Name = "atracdencReset", Text = "追加設定をすべて無効に戻す", AutoSize = true };
        reset.Click += (_,_) => ResetAtracdencSettings();
        SettingsHelp.AddMissing(toolTip_info, reset, "このタブの追加オプションと直接編集をすべて無効にし、コマンドを既定に戻します。OK を押すまでは保存しません。", "Disable all extra options and direct editing in this tab, restoring default commands. Not saved until OK is pressed.", "关闭此标签页的所有附加选项和直接编辑，恢复默认命令。点击 OK 前不会保存。");
        SettingsLayout.Add(flow, reset);
        var viewport = new ModernSettingsScroller(flow, "atracdenc") { Name = "atracdencViewport" };
        tab.Controls.Add(viewport); tabControl_Main.TabPages.Add(tab);
        SettingsLayout.MakeResizable(this, tabControl_Main, button_OK, button_Cancel);
        atracdencEnabled.CheckedChanged += (_,_) => RefreshAtracdencEditing();
        atracdencManual.CheckedChanged += (_,_) => {
            if (!atracdencManual.Checked)
            {
                try { foreach (var page in atracdencPages.Values) page.LoadOptions(page.ValidatedOptions()); }
                catch (ArgumentException ex) { atracdencManual.Checked = true; MessageBox.Show(this, ex.Message, "atracdenc", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
            RefreshAtracdencEditing();
        };
    }

    private void RefreshAtracdencEditing()
    {
        foreach (var page in atracdencPages.Values) page.SetEditing(atracdencEnabled.Checked, atracdencManual.Checked);
    }
    private void ResetAtracdencSettings()
    {
        // Clear invalid drafts before switching out of manual mode, which validates.
        foreach (var page in atracdencPages.Values) page.LoadOptions("");
        atracdencEnabled.Checked = false; atracdencManual.Checked = false;
        RefreshAtracdencEditing();
    }
    private void LoadAtracdencSettings()
    {
        bool invalid = false;
        foreach (var entry in atracdencPages)
        {
            string text = Utils.GetString(AtracdencOptions.Key(entry.Key));
            try { entry.Value.LoadOptions(text); }
            catch (ArgumentException) { entry.Value.LoadInvalid(text); invalid = true; }
        }
        atracdencManual.Checked = invalid || Utils.GetBool(AtracdencOptions.ManualKey, false);
        atracdencEnabled.Checked = Utils.GetBool(AtracdencOptions.EnabledKey, false);
        RefreshAtracdencEditing();
    }
    private bool ValidateAtracdencSettings()
    {
        try { foreach (var page in atracdencPages.Values) _ = page.ValidatedOptions(); return true; }
        catch (ArgumentException ex) { MessageBox.Show(this, ex.Message, "atracdenc", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
    }
    private void SaveAtracdencSettings()
    {
        Config.Entry[AtracdencOptions.EnabledKey].Value = atracdencEnabled.Checked.ToString();
        Config.Entry[AtracdencOptions.ManualKey].Value = atracdencManual.Checked.ToString();
        foreach (var entry in atracdencPages) Config.Entry[AtracdencOptions.Key(entry.Key)].Value = entry.Value.ValidatedOptions();
    }

    private sealed partial class AtracdencPage : GroupBox
    {
        private readonly AtracdencMode mode;
        private readonly TableLayoutPanel options = SettingsLayout.Column();
        private readonly TableLayoutPanel body = SettingsLayout.Column();
        private readonly TextBox command = new SettingsCommandTextBox() { Multiline = true, WordWrap = true, Height = 62, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox bfu = new() { Text = "BFU の使用数を固定 (--bfuidxconst)", AutoSize = true };
        private readonly NumericUpDown bfuValue = new() { Minimum = 1, Maximum = 8, Value = 8, Width = 70 };
        private readonly CheckBox fast = new() { Text = "BFU を高速探索 (--bfuidxfast)", AutoSize = true };
        private readonly CheckBox transient = new() { Text = "トランジェント検出を無効化 (--notransient)", AutoSize = true };
        private readonly NumericUpDown transientValue = new() { Minimum = 0, Maximum = 7, Width = 70 };
        private readonly CheckBox gha = new() { Text = "GHA 診断マスク (--advanced=ghadbg)", AutoSize = true };
        private readonly NumericUpDown ghaValue = new() { Minimum = 0, Maximum = 7, Value = 7, Width = 70 };
        private readonly CheckBox quiet = new() { Text = "標準出力の詳細表示を抑止 (--nostdout)", AutoSize = true };
        private bool loading;
        internal AtracdencPage(AtracdencMode mode)
        {
            this.mode = mode; Text = mode switch { AtracdencMode.Atrac1 => "ATRAC1 / MiniDisc SP エンコード", AtracdencMode.Atrac3Plus => "ATRAC3plus / OMA エンコード", _ => "ATRAC1 / AEA デコード" };
            AutoSize = false; Padding = new Padding(10); Margin = new Padding(0,12,0,0);
            Controls.Add(body); SettingsLayout.Add(body, options);
            body.SizeChanged += (_, _) => Height = body.Height + Font.Height + Padding.Vertical + 1;
            void Row(CheckBox check, NumericUpDown number) => SettingsLayout.Add(options, SettingsLayout.Row(check, number));
            if (mode == AtracdencMode.Atrac1) { Row(bfu,bfuValue); SettingsLayout.Add(options, fast); Row(transient,transientValue); SettingsLayout.Add(options, new Label { Text = "マスク: 1=低域、2=中域、4=高域を短い MDCT 窓に固定。0 は全帯域を長い窓に固定。", AutoSize = true }); }
            if (mode == AtracdencMode.Atrac3Plus) { Row(gha,ghaValue); SettingsLayout.Add(options, new Label { Text = "マスク: 1=入力、2=トーン、4=残差。7 が通常相当。0～6 は音が欠落・無音になる診断用設定です。", AutoSize = true }); }
            SettingsLayout.Add(options, quiet); SettingsLayout.Add(body, command, 0);
            foreach (var check in new[] { bfu, fast, transient, gha, quiet }) check.CheckedChanged += (_,_) => Regenerate();
            foreach (var number in new[] { bfuValue, transientValue, ghaValue }) number.ValueChanged += (_,_) => Regenerate();
            Regenerate();
        }
        internal void SetEditing(bool enabled, bool manual) { options.Enabled = enabled && !manual; command.ReadOnly = !enabled || !manual; }
        internal string ValidatedOptions() => AtracdencOptions.ParseCommand(command.Text, mode);
        internal void LoadInvalid(string text) => command.Text = AtracdencOptions.Prefix(mode) + " " + text;
        internal void LoadOptions(string text)
        {
            loading = true;
            try {
                var tokens = AtracdencOptions.ParseOptions(text, mode);
                bfu.Checked = tokens.Any(t=>t.StartsWith("--bfuidxconst=")); fast.Checked = tokens.Contains("--bfuidxfast");
                transient.Checked = tokens.Any(t=>t.StartsWith("--notransient")); gha.Checked = tokens.Any(t=>t.StartsWith("--advanced=")); quiet.Checked = tokens.Contains("--nostdout");
                if(bfu.Checked) bfuValue.Value = int.Parse(tokens.Single(t=>t.StartsWith("--bfuidxconst=")).Split('=')[1]);
                if(transient.Checked) { string t=tokens.Single(t=>t.StartsWith("--notransient")); transientValue.Value=t.Contains('=')?int.Parse(t.Split('=')[1]):0; }
                if(gha.Checked) ghaValue.Value=int.Parse(tokens.Single(t=>t.StartsWith("--advanced=")).Split('=')[2]);
                command.Text = AtracdencOptions.Prefix(mode) + (tokens.Length == 0 ? "" : " " + string.Join(" ",tokens));
            } finally { loading = false; }
        }
        private void Regenerate()
        {
            bfuValue.Enabled=bfu.Checked; transientValue.Enabled=transient.Checked; ghaValue.Enabled=gha.Checked;
            if(loading) return;
            var extra=new List<string>();
            if(mode==AtracdencMode.Atrac1) { if(bfu.Checked)extra.Add("--bfuidxconst="+bfuValue.Value); if(fast.Checked)extra.Add("--bfuidxfast"); if(transient.Checked)extra.Add("--notransient="+transientValue.Value); }
            if(mode==AtracdencMode.Atrac3Plus&&gha.Checked)extra.Add("--advanced=ghadbg="+ghaValue.Value);
            if(quiet.Checked)extra.Add("--nostdout");
            command.Text=AtracdencOptions.Prefix(mode)+(extra.Count==0?"":" "+string.Join(" ",extra));
        }
    }
}
