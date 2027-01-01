namespace ATRACTool_Reloaded.ModernUI;

// A bounded-width column lets labels wrap and rows grow without horizontal scrolling.
internal static class SettingsLayout
{
    internal static TableLayoutPanel Column() => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Dock = DockStyle.Top, ColumnCount = 1, RowCount = 0,
        Margin = Padding.Empty, ColumnStyles = { new ColumnStyle(SizeType.Percent, 100) }
    };

    internal static void Add(TableLayoutPanel column, Control control, int gap = 6)
    {
        int row = column.RowCount++;
        column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Dock = DockStyle.Top;
        control.Margin = new Padding(0, 0, 0, gap);
        column.Controls.Add(control, 0, row);
    }

    internal static TableLayoutPanel Row(Control stretch, params Control[] trailing)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top, ColumnCount = trailing.Length + 1, RowCount = 1,
            Margin = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stretch.Dock = DockStyle.Fill;
        stretch.Margin = new Padding(0, 0, 6, 0);
        row.Controls.Add(stretch, 0, 0);
        for (int i = 0; i < trailing.Length; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            trailing[i].Anchor = AnchorStyles.Top | AnchorStyles.Right;
            trailing[i].Margin = new Padding(0, 0, i + 1 == trailing.Length ? 0 : 6, 0);
            row.Controls.Add(trailing[i], i + 1, 0);
        }
        // Native combo boxes can be slightly taller than GetPreferredSize at
        // enlarged fonts. Include their realized height in the row's minimum.
        row.Layout += (_, _) => row.MinimumSize = new Size(0,
            trailing.Length == 0 ? 0 : trailing.Max(c => c.Height + c.Margin.Vertical));
        return row;
    }

    internal static void MakeResizable(Form form, TabControl tabs, Button ok, Button cancel)
    {
        Size originalClient = form.ClientSize;
        form.FormBorderStyle = FormBorderStyle.Sizable;
        var footer = new FlowLayoutPanel
        {
            Name = "settingsFooter", Dock = DockStyle.Bottom, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Padding = new Padding(12, 8, 12, 10)
        };
        foreach (var button in new[] { cancel, ok })
        {
            button.MinimumSize = button.Size;
            button.AutoSize = true;
            button.Margin = new Padding(6, 0, 0, 0);
            footer.Controls.Add(button);
        }
        form.Controls.Add(footer);
        tabs.Dock = DockStyle.Fill;
        tabs.BringToFront();
        form.MinimumSize = originalClient + (form.Size - form.ClientSize);
    }
}
