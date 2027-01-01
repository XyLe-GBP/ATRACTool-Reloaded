using System.Globalization;
using System.Text;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

internal enum AtracdencMode { Atrac1, Atrac3Plus, Decode }

internal static class AtracdencOptions
{
    internal const string EnabledKey = "Atracdenc_AdvancedEnabled";
    internal const string ManualKey = "Atracdenc_ManualEditing";
    internal static string Key(AtracdencMode mode) => "Atracdenc_" + mode + "Options";
    internal static string Prefix(AtracdencMode mode) => mode switch {
        AtracdencMode.Atrac1 => "atracdenc -e atrac1 -i $InFile -o $OutFile",
        AtracdencMode.Atrac3Plus => "atracdenc -e atrac3plus -i $InFile -o $OutFile",
        _ => "atracdenc -d -i $InFile -o $OutFile"
    };

    // Only the additional switches are persisted. Required arguments always come
    // from the caller, never from a user-supplied input/output path or shell text.
    internal static string[] Current(AtracdencMode mode) => Utils.GetBool(EnabledKey, false)
        ? ParseOptions(Utils.GetString(Key(mode)), mode) : [];

    internal static string[] Build(AtracdencMode mode, string input, string output)
    {
        PortableAtracAudio.GuardDistinctPaths(input, output);
        string[] required = mode == AtracdencMode.Decode ? ["-d", "-i", input, "-o", output]
            : ["-e", mode == AtracdencMode.Atrac1 ? "atrac1" : "atrac3plus", "-i", input, "-o", output];
        return [..required, ..Current(mode)];
    }

    internal static string ParseCommand(string command, AtracdencMode mode)
    {
        string[] tokens = Tokenize(command), required = Tokenize(Prefix(mode));
        if (tokens.Length < required.Length || !tokens.Take(required.Length).SequenceEqual(required))
            throw new ArgumentException("実行名・モード・-i $InFile・-o $OutFile は変更できません。追加オプションは末尾で編集してください。");
        return string.Join(" ", ParseOptions(string.Join(" ", tokens.Skip(required.Length)), mode));
    }

    internal static string[] ParseOptions(string text, AtracdencMode mode)
    {
        string[] tokens = Tokenize(text);
        var result = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < tokens.Length; i++)
        {
            string[] pair = tokens[i].Split('=', 2); string option = pair[0]; string? value = pair.Length == 2 ? pair[1] : null;
            if (!seen.Add(option)) throw new ArgumentException("オプションが重複しています: " + option);
            switch (option)
            {
                case "--nostdout" when value is null:
                    result.Add(option); break;
                case "--bfuidxfast" when mode == AtracdencMode.Atrac1 && value is null:
                    result.Add(option); break;
                case "--bfuidxconst" when mode == AtracdencMode.Atrac1:
                    value ??= ++i < tokens.Length ? tokens[i] : "";
                    result.Add(option + "=" + Number(value, 1, 8)); break;
                case "--notransient" when mode == AtracdencMode.Atrac1:
                    result.Add(value is null ? option : option + "=" + Number(value, 0, 7)); break;
                case "--advanced" when mode == AtracdencMode.Atrac3Plus:
                    value ??= ++i < tokens.Length ? tokens[i] : "";
                    if (!value.StartsWith("ghadbg=", StringComparison.Ordinal)) throw new ArgumentException("--advanced は ghadbg=0～7 のみ使用できます。");
                    result.Add(option + "=ghadbg=" + Number(value[7..], 0, 7)); break;
                default: throw new ArgumentException("この処理で使用できないオプションです: " + tokens[i]);
            }
        }
        if (seen.Contains("--bfuidxconst") && seen.Contains("--bfuidxfast"))
            throw new ArgumentException("BFU 固定と BFU 高速探索は同時に指定できません。");
        return result.ToArray();
    }

    private static string Number(string value, int min, int max)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < min || number > max)
            throw new ArgumentException($"値は {min}～{max} の整数で指定してください: {value}");
        return number.ToString(CultureInfo.InvariantCulture);
    }

    private static string[] Tokenize(string text)
    {
        if (text.Length > 2048) throw new ArgumentException("コマンドが長すぎます。");
        var tokens = new List<string>(); var token = new StringBuilder(); bool quoted = false;
        foreach (char c in text)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (char.IsWhiteSpace(c) && !quoted) { if (token.Length != 0) { tokens.Add(token.ToString()); token.Clear(); } continue; }
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '=' or '$' or '_'))
                throw new ArgumentException("コマンドには設定項目と $InFile / $OutFile だけを指定してください。");
            token.Append(c);
        }
        if (quoted) throw new ArgumentException("引用符が閉じていません。");
        if (token.Length != 0) tokens.Add(token.ToString());
        return tokens.ToArray();
    }
}
