using System.Windows;
using System.Windows.Automation;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Globalization;
using WpfScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using Size = System.Drawing.Size;
using Point = System.Drawing.Point;
using MouseEventArgs = System.Windows.Forms.MouseEventArgs;

namespace ATRACTool_Reloaded.ModernUI;

// Native settings keep their controls, tab order and events. Only the scrollbar
// is WPF, retaining its standard ScrollBar automation peer and drag behavior.
internal sealed class ModernSettingsScroller : UserControl
{
    private readonly Panel viewport = new() { TabStop = false, AutoScroll = false };
    private readonly ElementHost barHost = new() { TabStop = true, TabIndex = 1 };
    private readonly WpfScrollBar bar = new() { Minimum = 0, Focusable = true };
    private readonly TableLayoutPanel content;
    private bool arranging;
    private int wheelRemainder;

    internal ModernSettingsScroller(TableLayoutPanel content, string tabName = "General")
    {
        WpfBootstrap.Ensure();
        Name = "generalSettingsScroller";
        Dock = DockStyle.Fill;
        TabStop = false;
        this.content = content;
        content.Dock = DockStyle.None;
        content.AutoSize = false;
        content.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        var resources = new ResourceDictionary { Source = new Uri("/ATRACTool-Reloaded;component/src/XAMLForms/SettingsScrollBar.xaml", UriKind.Relative) };
        bar.Resources.MergedDictionaries.Add(resources);
        bar.Style = (System.Windows.Style)resources["SettingsScrollBar"];
        RefreshTheme();
        string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        AutomationProperties.SetName(bar, language switch { "ja" => $"{tabName} 設定のスクロール", "zh" => $"{tabName} 设置滚动", _ => $"{tabName} settings scroll" });
        string help = language switch { "ja" => "上下矢印、Page Up/Down、Home/End で移動できます。", "zh" => "使用上下箭头、Page Up/Down 和 Home/End 滚动。", _ => "Scroll with Up/Down, Page Up/Down and Home/End." };
        AutomationProperties.SetHelpText(bar, help);
        bar.ToolTip = help;
        bar.ValueChanged += BarValueChanged;
        bar.PreviewMouseWheel += (_, e) => { ScrollWheel(e.Delta); e.Handled = true; };
        bar.PreviewKeyDown += (_, e) => { if (ScrollKey(e.Key)) e.Handled = true; };
        barHost.Child = bar;
        viewport.Controls.Add(content);
        Controls.Add(viewport);
        Controls.Add(barHost);
        AttachFocus(content);
        content.Layout += (_, _) => PerformLayout();
        FontChanged += (_, _) => PerformLayout();
        DpiChangedAfterParent += (_, _) => PerformLayout();
    }

    internal void RefreshTheme()
    {
        // ElementHost is outside Application.Windows. Give this visual tree its
        // own palette so theme changes invalidate its DynamicResource bindings.
        ModernWpfTheme.ApplyResources(bar.Resources);
        BackColor = ThemeColors.Window;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (arranging || content is null || IsDisposed || Disposing) return;
        arranging = true;
        try
        {
            int barWidth = Math.Max(18, (int)Math.Round(18 * DeviceDpi / 96d));
            bool needsBar = false;
            int height = 0, width = 0;
            // A newly needed bar reduces the content width, so measure again.
            for (int pass = 0; pass < 2; pass++)
            {
                width = Math.Max(1, ClientSize.Width - (needsBar ? barWidth : 0));
                content.Width = width;
                content.PerformLayout();
                height = content.GetPreferredSize(new Size(width, 0)).Height;
                if (needsBar || height <= ClientSize.Height) break;
                needsBar = true;
            }
            viewport.SetBounds(0, 0, width, ClientSize.Height);
            content.Size = new Size(width, height);
            barHost.SetBounds(width, 0, barWidth, ClientSize.Height);
            barHost.Visible = needsBar;
            bar.ViewportSize = Math.Max(0, ClientSize.Height);
            bar.SmallChange = Math.Max(20, Font.Height * 2);
            bar.LargeChange = Math.Max(bar.SmallChange, ClientSize.Height * 0.9);
            bar.Maximum = Math.Max(0, height - ClientSize.Height);
            bar.Value = Math.Clamp(bar.Value, 0, bar.Maximum);
            ApplyOffset();
        }
        finally { arranging = false; }
    }

    private void BarValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ApplyOffset();
    private void ApplyOffset() => content.Location = new Point(0, -(int)Math.Round(bar.Value));

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollWheel(e.Delta);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }
    internal void ScrollWheel(int delta)
    {
        int lines = SystemInformation.MouseWheelScrollLines;
        if (lines == 0) return;
        wheelRemainder += delta;
        int steps = wheelRemainder / 120;
        wheelRemainder %= 120;
        double amount = lines < 0 ? bar.LargeChange : lines * bar.SmallChange;
        bar.Value = Math.Clamp(bar.Value - steps * amount, 0, bar.Maximum);
    }
    private bool ScrollKey(Key key)
    {
        double value;
        switch (key)
        {
            case Key.Up: value = bar.Value - bar.SmallChange; break;
            case Key.Down: value = bar.Value + bar.SmallChange; break;
            case Key.PageUp: value = bar.Value - bar.LargeChange; break;
            case Key.PageDown: value = bar.Value + bar.LargeChange; break;
            case Key.Home: value = 0; break;
            case Key.End: value = bar.Maximum; break;
            default: return false;
        }
        bar.Value = Math.Clamp(value, 0, bar.Maximum);
        return true;
    }
    private void AttachFocus(Control control)
    {
        control.Enter += (_, _) => { if (!control.HasChildren) EnsureVisible(control); };
        control.ControlAdded += (_, e) => { if (e.Control is not null) AttachFocus(e.Control); };
        int tabIndex = 0;
        foreach (Control child in control.Controls)
        {
            child.TabIndex = tabIndex++;
            AttachFocus(child);
        }
    }
    private void EnsureVisible(Control control)
    {
        int top = control.Top;
        for (Control? parent = control.Parent; parent is not null && parent != content; parent = parent.Parent) top += parent.Top;
        int bottom = top + control.Height;
        double value = bar.Value;
        if (top < value) value = top - 6;
        else if (bottom > value + viewport.Height) value = bottom - viewport.Height + 6;
        bar.Value = Math.Clamp(value, 0, bar.Maximum);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            bar.ValueChanged -= BarValueChanged;
            barHost.Child = null;
        }
        base.Dispose(disposing);
    }
}
