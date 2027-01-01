using System.Globalization;

namespace ATRACTool_Reloaded.ModernUI;

internal static class SettingsHelp
{
    internal static void AddMissing(ToolTip tips, Control control, string ja, string en, string zh)
    {
        if (!string.IsNullOrWhiteSpace(tips.GetToolTip(control))) return;
        string text = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "ja" => ja, "zh" => zh, _ => en };
        tips.SetToolTip(control, text);
        if (string.IsNullOrWhiteSpace(control.AccessibleDescription)) control.AccessibleDescription = text;
    }

    internal static void CopyMissing(ToolTip tips, Control source, params Control[] labels)
    {
        string? text = tips.GetToolTip(source);
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var label in labels) AddMissing(tips, label, text, text, text);
    }
}
