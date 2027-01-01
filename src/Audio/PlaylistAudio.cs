using System.Buffers.Binary;
using System.IO;
using NAudio.Wave;

namespace ATRACTool_Reloaded;
internal sealed record PlaylistAudioInfo(string Name, double? Seconds, PortableAtracInfo? Atrac = null);
internal static class PlaylistAudio
{
    public const string Filter = "ATRAC1 / DSD / PCM WAV / FLAC / Walkman OMA|*.aea;*.dsf;*.dff;*.wav;*.flac;*.oma|All files|*.*";
    public static PlaylistAudioInfo Identify(string path)
    {
        if (!LocalPlaylist.SupportedExtension(path)) throw new NotSupportedException("対応形式: .aea, .oma (Walkman ATRAC3plus), .dsf, 非圧縮.dff, PCM/float .wav, .flac。生PCMは形式情報がないためWAVへ変換してください。");
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".oma" && ManagedAudioConverter.IsPcmWave(path)) ext = ".wav";
        if (ext is ".aea" or ".oma") { var format = PortableAtracAudio.Identify(path); return new(format.Kind == PortableAtracKind.Aea ? "ATRAC1 / AEA" : "ATRAC3plus / OMA", format.Seconds, format); }
        if (ext == ".wav")
        {
            using var wave = new WaveFileReader(path);
            if (wave.WaveFormat.Encoding is not (WaveFormatEncoding.Pcm or WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible) || wave.WaveFormat.Channels is < 1 or > 2 || wave.Length <= 0)
                throw new NotSupportedException("このプレイリストではmono/stereoのPCM/float WAVを使用してください。");
            return new("PCM WAV / " + wave.WaveFormat.BitsPerSample + " bit", wave.TotalTime.TotalSeconds);
        }
        using var source = File.OpenRead(path); Span<byte> magic = stackalloc byte[4]; source.ReadExactly(magic);
        if (ext == ".dsf" && magic.SequenceEqual("DSD "u8)) {
            source.Position = 0; Span<byte> header = stackalloc byte[92]; source.ReadExactly(header);
            ulong declaredSize = BinaryPrimitives.ReadUInt64LittleEndian(header[12..20]);
            int channels = BinaryPrimitives.ReadInt32LittleEndian(header[52..56]);
            int rate = BinaryPrimitives.ReadInt32LittleEndian(header[56..60]);
            ulong samples = BinaryPrimitives.ReadUInt64LittleEndian(header[64..72]);
            ulong dataSize = BinaryPrimitives.ReadUInt64LittleEndian(header[84..92]);
            if (BinaryPrimitives.ReadUInt64LittleEndian(header[4..12]) != 28 || declaredSize != (ulong)source.Length ||
                !header[28..32].SequenceEqual("fmt "u8) || BinaryPrimitives.ReadUInt64LittleEndian(header[32..40]) != 52 ||
                !header[80..84].SequenceEqual("data"u8) || channels is < 1 or > 2 || rate <= 0 || samples == 0 || dataSize <= 12 || dataSize > (ulong)source.Length - 80)
                throw new InvalidDataException("Invalid or unsupported DSF header.");
            return new("DSD / DSF", (double)samples / rate);
        }
        if (ext == ".dff" && magic.SequenceEqual("FRM8"u8)) { AtracPcmPipeline.ValidateDffCompression(source); return new("DSD / DFF", null); }
        if (ext == ".flac" && magic.SequenceEqual("fLaC"u8)) return new("FLAC", null);
        throw new InvalidDataException("拡張子と音声ヘッダーが一致しません。");
    }
    public static bool RequiresFfmpeg(string path) => AtracPcmPipeline.IsDsd(path) ||
        (Path.GetExtension(path).Equals(".oma", StringComparison.OrdinalIgnoreCase) && !ManagedAudioConverter.IsPcmWave(path)) ||
        (Path.GetExtension(path).Equals(".aea", StringComparison.OrdinalIgnoreCase) && !File.Exists(Path.Combine(AppContext.BaseDirectory, "res", "atracdenc.exe")));
    public static void Decode(string source, string destination, CancellationToken token, Action<string>? trace)
    {
        var info = Identify(source);
        if (info.Atrac is not null) PortableAtracAudio.DecodePreview(source, destination, token, trace);
        else if (Path.GetExtension(source).Equals(".oma", StringComparison.OrdinalIgnoreCase))
            ManagedAudioConverter.DecodeToWave(source, destination, 44100, token);
        else AtracPcmPipeline.Normalize(source, destination, 44100, false, token, trace);
    }
    // Consume expected cancellation inside the worker instead of surfacing it
    // as a user-unhandled exception at the Task.Run boundary in the debugger.
    internal static (bool Completed, string? Diagnostic) TryDecodePreview(
        string source, string destination, CancellationToken token, Action<string>? log)
    {
        string? diagnostic = null;
        bool completed = AudioWorkSession.TryComplete(() => Decode(source, destination, token, message =>
        {
            log?.Invoke(message);
            if (message.StartsWith("FFMPEG_DIAGNOSTIC:", StringComparison.Ordinal)) diagnostic = message;
        }), token);
        return completed && !token.IsCancellationRequested ? (true, diagnostic) : (false, null);
    }
    public static void ExportWaveBatch(string[] sources, string[] destinations, CancellationToken token, Action<string>? trace)
    {
        if (sources.Length == 0 || sources.Length != destinations.Length) throw new ArgumentException("入力と出力を同じ件数指定してください。");
        var used = sources.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string destination in destinations)
            if (!used.Add(Path.GetFullPath(destination)) || File.Exists(destination) || Directory.Exists(destination)) throw new IOException("出力が入力／既存ファイルと競合しています: " + destination);
        foreach (string source in sources) { token.ThrowIfCancellationRequested(); Identify(source); if (RequiresFfmpeg(source)) FfmpegDependency.Require(token); }
        using var session = new AudioWorkSession(); var staged = new List<string>();
        foreach (string source in sources) { token.ThrowIfCancellationRequested(); string wave = session.NewPath(".wav"); trace?.Invoke("Decode: " + source); Decode(source, wave, token, trace); staged.Add(wave); }
        for (int i = 0; i < staged.Count; i++) { token.ThrowIfCancellationRequested(); AtracPcmPipeline.PublishPcm(staged[i], destinations[i], false, token); trace?.Invoke("Saved: " + destinations[i]); }
    }
}
