using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ATRACTool_Reloaded;

// Input values seek immediately; timer updates never seek back into the audio reader.
internal sealed class PlaylistPositionSlider : Slider
{
    private bool playbackUpdate;
    public bool IsDragging { get; private set; }
    public event EventHandler? SeekRequested;
    public void SetPlaybackValue(double value)
    {
        playbackUpdate = true;
        try { Value = value; } finally { playbackUpdate = false; }
    }
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        if (!playbackUpdate) SeekRequested?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!IsEnabled) return;
        Focus(); IsDragging = CaptureMouse(); MoveToPointer(e); e.Handled = true;
    }
    protected override void OnPreviewMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        if (IsDragging && e.LeftButton == MouseButtonState.Pressed) { MoveToPointer(e); e.Handled = true; }
        base.OnPreviewMouseMove(e);
    }
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsDragging) { MoveToPointer(e); ReleaseMouseCapture(); e.Handled = true; }
        base.OnPreviewMouseLeftButtonUp(e);
    }
    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        IsDragging = false; base.OnLostMouseCapture(e);
    }
    private void MoveToPointer(System.Windows.Input.MouseEventArgs e)
    {
        if (Template.FindName("PART_Track", this) is not Track track) return;
        double thumb = track.Thumb?.ActualWidth ?? 0;
        double width = track.ActualWidth - thumb;
        if (width > 0) Value = Minimum + Math.Clamp((e.GetPosition(track).X - thumb / 2) / width, 0, 1) * (Maximum - Minimum);
    }
}
