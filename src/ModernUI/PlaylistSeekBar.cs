using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace ATRACTool_Reloaded.ModernUI;

internal sealed class PlaylistSeekBar : Control
{
    public const int Maximum = 10000;
    private int value;
    [DefaultValue(0)]
    public int Value { get => value; set { this.value = Math.Clamp(value, 0, Maximum); Invalidate(); } }
    public bool IsDragging { get; private set; }
    public event EventHandler? SeekRequested;

    public PlaylistSeekBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = 32; TabStop = true; Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider; AccessibleName = "再生位置 / Playback position";
        AccessibleDescription = "左右キーで移動、Home/Endで先頭/末尾へ移動";
    }
    public void SetPlaybackValue(int position) { if (!IsDragging) Value = position; }
    protected override AccessibleObject CreateAccessibilityInstance() => new SeekAccessibility(this);
    private sealed class SeekAccessibility(PlaylistSeekBar owner) : ControlAccessibleObject(owner)
    {
        public override string? Value
        {
            get => $"{owner.Value * 100.0 / Maximum:0}%";
            set
            {
                if (!owner.Enabled || !double.TryParse(value?.TrimEnd('%'), out double percent) || !double.IsFinite(percent)) return;
                owner.Value = (int)(Math.Clamp(percent, 0, 100) * Maximum / 100);
                owner.SeekRequested?.Invoke(owner, EventArgs.Empty);
            }
        }
    }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (!Enabled) return;
        int? next = e.KeyCode switch { Keys.Left or Keys.Down => Value - 100, Keys.Right or Keys.Up => Value + 100,
            Keys.PageDown => Value - 1000, Keys.PageUp => Value + 1000, Keys.Home => 0, Keys.End => Maximum, _ => null };
        if (next is null) return;
        Value = next.Value; SeekRequested?.Invoke(this, EventArgs.Empty); e.Handled = e.SuppressKeyPress = true;
    }
    private int RailMargin => Math.Max(10, (int)(12 * DeviceDpi / 96f));
    private void SeekAt(int x)
    {
        Value = (int)Math.Round(Maximum * Math.Clamp((x - RailMargin) / (double)Math.Max(1, Width - RailMargin * 2), 0, 1));
        SeekRequested?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus(); IsDragging = true; Capture = true; SeekAt(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Enabled && IsDragging) SeekAt(e.X); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e); if (!IsDragging || e.Button != MouseButtons.Left) return;
        if (Enabled) SeekAt(e.X); IsDragging = false; Capture = false;
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) IsDragging = false; }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (!Enabled) { IsDragging = false; Capture = false; } Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f, y = Height / 2f, left = RailMargin, right = Math.Max(left, Width - RailMargin);
        float x = left + (right - left) * Value / Maximum;
        using var rail = new Pen(ThemeColors.Border, 4 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var progress = new Pen(Enabled ? ThemeColors.Accent : ThemeColors.Disabled, 4 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rail, left, y, right, y); if (Value > 0) g.DrawLine(progress, left, y, x, y);
        float radius = 6 * scale; using var thumb = new SolidBrush(Enabled ? ThemeColors.Accent : ThemeColors.DisabledText);
        g.FillEllipse(thumb, x - radius, y - radius, radius * 2, radius * 2);
        if (Focused && Enabled) { using var focus = new Pen(ThemeColors.Accent, scale); g.DrawEllipse(focus, x - radius - 3 * scale, y - radius - 3 * scale, (radius + 3 * scale) * 2, (radius + 3 * scale) * 2); }
    }
}
