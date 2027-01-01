using System.IO;

namespace ATRACTool_Reloaded;
internal sealed class FormPlaylistEditor : Form
{
    private LocalPlaylist document = new();
    private readonly ListView entries = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
    private readonly Label summary = new() { Dock = DockStyle.Bottom, Height = 48 };
    private bool dirty;
    internal FormPlaylistEditor()
    {
        Text = "プレイリスト作成・編集"; Width = 1000; Height = 520; StartPosition = FormStartPosition.CenterParent;
        entries.Columns.Add("種類", 110); entries.Columns.Add("パス（フォルダーは直下だけを再生時に読み込みます）", 800);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 75, AutoSize = true };
        Add(actions, "新規", () => { if (ConfirmDiscard()) { document = new(); dirty = false; RefreshEntries(); } });
        Add(actions, "開く・編集", Open);
        Add(actions, "ファイル追加", AddFiles); Add(actions, "フォルダー追加", AddFolder);
        Add(actions, "削除", () => { if (Selected >= 0) { document.Entries.RemoveAt(Selected); Changed(); } });
        Add(actions, "上へ", () => MoveEntry(-1)); Add(actions, "下へ", () => MoveEntry(1));
        Add(actions, "保存", () => Save(false)); Add(actions, "名前を付けて保存", () => Save(true));
        Add(actions, "再生", () => { using var player = new WindowPortablePlaylist(playlist: document.Snapshot(), autoPlay: true); player.ShowDialog(this); });
        Controls.Add(entries); Controls.Add(summary); Controls.Add(actions);
        FormClosing += (_, e) => { if (!ConfirmDiscard()) e.Cancel = true; };
        RefreshEntries();
    }
    private int Selected => entries.SelectedIndices.Count == 0 ? -1 : entries.SelectedIndices[0];
    private static void Add(Control panel, string text, Action action) { var button = new Button { Text = text, AutoSize = true }; button.Click += (_, _) => action(); panel.Controls.Add(button); }
    private void Changed(int selected = -1) { dirty = true; RefreshEntries(); if (selected >= 0) entries.Items[selected].Selected = true; }
    private void RefreshEntries()
    {
        entries.Items.Clear();
        foreach (var entry in document.Entries) entries.Items.Add(new ListViewItem([entry.IsFolder ? "フォルダー" : "ファイル", entry.Path]));
        Text = "プレイリスト作成・編集 — " + (document.FilePath ?? "新規") + (dirty ? " *" : "");
        summary.Text = $"{document.Entries.Count}項目。順序・重複を保持します。フォルダー内はファイル名順、サブフォルダーは含めません。\nUTF-8 .atplaylist。相対パスの基準: {document.BaseDirectory}";
    }
    private void AddFiles()
    {
        using var picker = new OpenFileDialog { Filter = PlaylistAudio.Filter, Multiselect = true, RestoreDirectory = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        foreach (string path in picker.FileNames) document.Entries.Add(new(false, path)); Changed();
    }
    private void AddFolder()
    {
        using var picker = new FolderBrowserDialog { Description = "音声があるフォルダー（直下のみ）", UseDescriptionForTitle = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        document.Entries.Add(new(true, picker.SelectedPath)); Changed();
    }
    private void MoveEntry(int delta)
    {
        int old = Selected, next = old + delta;
        if (old < 0 || next < 0 || next >= document.Entries.Count) return;
        (document.Entries[old], document.Entries[next]) = (document.Entries[next], document.Entries[old]); Changed(next);
    }
    private void Open()
    {
        if (!ConfirmDiscard()) return;
        using var picker = new OpenFileDialog { Filter = "ATRACTool playlist|*.atplaylist", RestoreDirectory = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try { var loaded = LocalPlaylist.Load(picker.FileName); document = loaded; dirty = false; RefreshEntries(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "読み込み失敗（編集中の内容は保持しています）", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    private bool Save(bool saveAs)
    {
        string? destination = document.FilePath;
        if (saveAs || destination is null)
        {
            using var picker = new SaveFileDialog { Filter = "ATRACTool playlist|*.atplaylist", DefaultExt = "atplaylist", AddExtension = true, OverwritePrompt = true, RestoreDirectory = true, FileName = destination is null ? "playlist.atplaylist" : Path.GetFileName(destination) };
            if (picker.ShowDialog(this) != DialogResult.OK) return false;
            destination = picker.FileName;
        }
        try { document.Save(destination); dirty = false; RefreshEntries(); return true; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "保存失敗（元のファイルを保持しています）", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
    }
    private bool ConfirmDiscard()
    {
        if (!dirty) return true;
        var result = MessageBox.Show(this, "プレイリストの変更を保存しますか？", "未保存の変更", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return result == DialogResult.No || (result == DialogResult.Yes && Save(false));
    }
}
