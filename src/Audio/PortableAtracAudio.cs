using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ATRACTool_Reloaded;

internal sealed record ToolRunResult(int ExitCode, string StandardOutput, string StandardError);

internal enum PortableAtracKind { Aea, WalkmanAtrac3Plus }
internal sealed record PortableAtracInfo(PortableAtracKind Kind, int Channels, int SampleRate, double Seconds, int BitRate);

// Container recognition deliberately excludes RIFF AT3 (PSP/PS3), ATRAC3 OMA and encrypted OMA.
internal static class PortableAtracAudio
{
    // File Open only intercepts the existing AEA/OMA entry types. Other extensions
    // (including PSP/PS3 AT3) retain their original routing. Codec identity comes
    // from the container, not the OMA extension. Playback validation stays in Identify.
    public static PortableAtracKind? ProbeFileOpenKind(string path)
    {
        string extension = Path.GetExtension(path);
        if (!extension.Equals(".aea", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".oma", StringComparison.OrdinalIgnoreCase)) return null;

        using var stream = File.OpenRead(path);
        byte[] header = new byte[1024];
        int count = stream.Read(header);
        if (count >= 265 && BinaryPrimitives.ReadUInt32LittleEndian(header) == 2048 && header[264] is 1 or 2)
            return PortableAtracKind.Aea;
        long offset = OmaHeaderOffset(header.AsSpan(0, count));
        if (offset > stream.Length - 96) return null;
        stream.Position = offset;
        stream.ReadExactly(header.AsSpan(0, 96));
        return header.AsSpan(0, 3).SequenceEqual("EA3"u8) && header[32] == 1
            ? PortableAtracKind.WalkmanAtrac3Plus : null;
    }

    private static long OmaHeaderOffset(ReadOnlySpan<byte> header)
    {
        if (header.Length < 10 || (!header[..3].SequenceEqual("ea3"u8) && !header[..3].SequenceEqual("ID3"u8))) return 0;
        if (header.Slice(6, 4).ToArray().Any(b => b >= 128)) throw new InvalidDataException("Invalid OMA tag size.");
        long offset = 10L + (header[6] << 21) + (header[7] << 14) + (header[8] << 7) + header[9];
        return (header[5] & 0x10) != 0 ? offset + 10 : offset;
    }

    public static PortableAtracInfo Identify(string path)
    {
        using var stream = File.OpenRead(path);
        byte[] header = new byte[1024];
        int count = stream.Read(header);
        if (count >= 1024 && BinaryPrimitives.ReadUInt32LittleEndian(header) == 2048 &&
            header[264] is 1 or 2 && stream.Length > 2048 && (stream.Length - 2048) % 212 == 0)
        {
            int channels = header[264];
            long units = (stream.Length - 2048) / 212;
            if (units % channels != 0) throw new InvalidDataException("Incomplete AEA channel frame.");
            return new(PortableAtracKind.Aea, channels, 44100, units / channels * 512.0 / 44100, 212 * 8 * 44100 * channels / 512);
        }
        long offset = OmaHeaderOffset(header.AsSpan(0, count));
        if (offset > stream.Length - 96) throw new InvalidDataException("Truncated audio header.");
        stream.Position = offset;
        stream.ReadExactly(header.AsSpan(0, 96));
        if (!header.AsSpan(0, 3).SequenceEqual("EA3"u8) || header[32] != 1)
            throw new NotSupportedException("This playlist accepts AEA / ATRAC1 and Walkman ATRAC3plus OMA only (not PSP/PS3 AT3).");
        int headerSize = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4, 2));
        if (headerSize < 96 || headerSize > 4096 || offset + headerSize >= stream.Length)
            throw new InvalidDataException("Invalid OMA audio header size.");
        if (header[6] != 255 || header[7] != 255)
            throw new NotSupportedException("Encrypted OMA is not supported by this player.");
        int parameters = (header[33] << 16) | (header[34] << 8) | header[35];
        int[] rates = [32000, 44100, 48000, 88200, 96000];
        int rateIndex = (parameters >> 13) & 7;
        int channelsOma = (parameters >> 10) & 7;
        int frameSize = ((parameters & 1023) + 1) * 8;
        if (rateIndex >= rates.Length || channelsOma is < 1 or > 2)
            throw new NotSupportedException("Only mono/stereo Walkman ATRAC3plus is supported.");
        long payload = stream.Length - offset - headerSize;
        if (payload % frameSize != 0) throw new InvalidDataException("Truncated OMA frame.");
        return new(PortableAtracKind.WalkmanAtrac3Plus, channelsOma, rates[rateIndex], payload / frameSize * 2048.0 / rates[rateIndex], (int)((long)frameSize * 8 * rates[rateIndex] / 2048));
    }

    public static string RequireFfmpeg() => FfmpegDependency.Require();

    public static void RequireDecoder(PortableAtracKind kind, CancellationToken token)
    {
        if (kind == PortableAtracKind.Aea && File.Exists(Path.Combine(AppContext.BaseDirectory, "res", "atracdenc.exe"))) RequireEncoder();
        else FfmpegDependency.Require(token);
    }

    public static string RequireEncoder()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "res", "atracdenc.exe");
        if (!File.Exists(path)) throw new FileNotFoundException("Bundled atracdenc is missing.", path);
        return path;
    }

    public static ToolRunResult RunTool(string executable, IEnumerable<string> arguments, CancellationToken token, Action<string>? trace = null)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        trace?.Invoke($"Tool: {Path.GetFileName(executable)} {string.Join(" ", start.ArgumentList)}");
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new IOException($"Could not start {executable}.");
        Task<string> stdout = ReadBoundedAsync(process.StandardOutput);
        Task<string> stderr = ReadBoundedAsync(process.StandardError);
        try
        {
            process.WaitForExitAsync(token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { } // Exited after the first check.
            process.WaitForExit(); // No output is removed until the writer has stopped.
            Task.WhenAll(stdout, stderr).GetAwaiter().GetResult();
            throw;
        }
        string diagnostic = stderr.GetAwaiter().GetResult();
        string output = stdout.GetAwaiter().GetResult();
        trace?.Invoke($"Exit: {process.ExitCode}\n{diagnostic}\n{output}");
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new IOException($"{Path.GetFileName(executable)} exited with code {process.ExitCode}.\n{diagnostic}\n{output}");
        return new(process.ExitCode, output, diagnostic);
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader)
    {
        char[] buffer = new char[4096];
        var result = new StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer)) != 0)
        {
            result.Append(buffer, 0, read);
            // Preserve the start AND the tail so EOF/I/O diagnostics cannot be truncated away.
            if (result.Length > 32768) result.Remove(8192, result.Length - 32768);
        }
        return result.ToString();
    }

    public static void DecodePreview(string source, string output, CancellationToken token, Action<string>? trace = null)
    {
        GuardDistinctPaths(source, output);
        PortableAtracInfo info = Identify(source);
        try
        {
            if (info.Kind == PortableAtracKind.Aea && File.Exists(Path.Combine(AppContext.BaseDirectory, "res", "atracdenc.exe")))
            {
                // This encoder's narrow-character file API cannot open Japanese source names.
                _ = AtracdencOptions.Current(AtracdencMode.Decode);
                using var staging = new AudioWorkSession();
                string stagedInput = staging.NewPath(".aea");
                string stagedOutput = staging.NewPath(".wav");
                File.Copy(source, stagedInput, overwrite: false);
                token.ThrowIfCancellationRequested();
                RunTool(RequireEncoder(), AtracdencOptions.Build(AtracdencMode.Decode, stagedInput, stagedOutput), token, trace);
                RepairAtracdencWave(stagedOutput);
                File.Copy(stagedOutput, output, overwrite: true);
            }
            else
                DecodeWithFfmpeg(source, output, info, token, trace);
            ValidatePcm(output, info.SampleRate, info.Channels);
        }
        catch { DeleteOutput(output); throw; }
    }

    internal static void DecodeWithFfmpeg(string source, string output, PortableAtracInfo info, CancellationToken token, Action<string>? trace = null)
    {
        GuardDistinctPaths(source, output);
        try
        {
            // Select the demuxer only after container identification. Never auto-probe AEA as MPEG video.
            var result = RunTool(FfmpegDependency.Require(token), ["-nostdin", "-v", "warning", "-y", "-f",
                info.Kind == PortableAtracKind.Aea ? "aea" : "oma", "-i", source, "-map", "0:a:0", "-vn", "-c:a", "pcm_s16le", output], token, trace);
            ValidatePcm(output, info.SampleRate, info.Channels);
            using var wave = new WaveFileReader(output);
            if (Math.Abs(wave.TotalTime.TotalSeconds - info.Seconds) > 0.15)
                throw new InvalidDataException("Decoded WAV duration does not match the input frames.\n" + result.StandardError);
            if (!string.IsNullOrWhiteSpace(result.StandardError))
                trace?.Invoke("FFMPEG_DIAGNOSTIC: Exit=0; PCM and duration validated. Review decoder messages (not automatically corruption):\n" + result.StandardError);
        }
        catch { DeleteOutput(output); throw; }
    }

    public static void ExportWaveBatch(string[] sources, string[] destinations, CancellationToken token, Action<string>? trace = null)
    {
        if (sources.Length == 0 || sources.Length != destinations.Length) throw new ArgumentException("Invalid WAV export list.");
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sourcePaths = sources.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < sources.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string destination = Path.GetFullPath(destinations[i]);
            if (!reserved.Add(destination) || sourcePaths.Contains(destination) || File.Exists(destination) || Directory.Exists(destination))
                throw new IOException("Output already exists or conflicts with an input. Choose a new WAV filename: " + destination);
            PortableAtracInfo info = Identify(sources[i]);
            RequireDecoder(info.Kind, token);
        }
        using var session = new AudioWorkSession();
        var staged = new List<string>();
        // Validate/decode every row before publishing anything; a failed row is never silently omitted.
        for (int i = 0; i < sources.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            trace?.Invoke($"WAV {i + 1}/{sources.Length}: {sources[i]}");
            string wave = session.NewPath(".wav");
            DecodePreview(sources[i], wave, token, trace);
            staged.Add(wave);
        }
        token.ThrowIfCancellationRequested();
        var published = new List<string>();
        for (int i = 0; i < staged.Count; i++)
        {
            try
            {
                // CreateNew protects against a destination created after preflight. Never delete it on failure.
                using (var output = new FileStream(destinations[i], FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    try { using var input = File.OpenRead(staged[i]); input.CopyTo(output); }
                    catch { output.Dispose(); File.Delete(destinations[i]); throw; }
                }
                published.Add(destinations[i]);
            }
            catch (Exception ex)
            {
                throw new IOException("WAV export stopped. Completed outputs:\n" +
                    (published.Count == 0 ? "(none)" : string.Join("\n", published)) + "\n" + ex.Message, ex);
            }
        }
    }


    // atracdenc 0.2.3 writes a valid PCM payload but leaves RIFF/data lengths at zero.
    internal static void RepairAtracdencWave(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (file.Length < 44 || file.Length - 8 > uint.MaxValue) throw new InvalidDataException("Invalid decoded WAV size.");
        byte[] header = new byte[12]; file.ReadExactly(header);
        if (!header.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !header.AsSpan(8, 4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("Decoder did not produce RIFF/WAVE.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) == 0)
        {
            file.Position = 4; WriteUInt32(file, checked((uint)(file.Length - 8)));
        }
        file.Position = 12;
        byte[] chunk = new byte[8];
        while (file.Position + 8 <= file.Length)
        {
            file.ReadExactly(chunk); uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(4));
            if (chunk.AsSpan(0, 4).SequenceEqual("data"u8))
            {
                if (size == 0) { long payload = file.Position; file.Position -= 4; WriteUInt32(file, checked((uint)(file.Length - payload))); }
                return;
            }
            file.Position += size + (size & 1);
        }
        throw new InvalidDataException("Decoded WAV has no data chunk.");
    }
    private static void WriteUInt32(Stream file, uint value) { Span<byte> data = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(data, value); file.Write(data); }
    public static void ValidatePcm(string path, int rate, int? channels = null)
    {
        using var reader = new WaveFileReader(path);
        WaveFormat f = reader.WaveFormat;
        if (f.Encoding != WaveFormatEncoding.Pcm || f.BitsPerSample != 16 || f.SampleRate != rate ||
            f.Channels is < 1 or > 2 || (channels.HasValue && f.Channels != channels) || reader.Length <= 0 || reader.Length % f.BlockAlign != 0)
            throw new InvalidDataException($"Invalid encoder PCM: {f}, bytes={reader.Length}.");
    }
    internal static void DeleteOutput(string path) { if (File.Exists(path)) File.Delete(path); }
    internal static void GuardDistinctPaths(string input, string output)
    {
        if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Input and output must be different files.");
    }
}

internal sealed class AudioWorkSession : IDisposable
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "ATRACTool", Guid.NewGuid().ToString("N"));
    public AudioWorkSession() => Directory.CreateDirectory(DirectoryPath);
    public string NewPath(string extension) => Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + extension);

    internal static bool TryComplete(Action action, CancellationToken token)
    {
        if (token.IsCancellationRequested) return false;
        try { action(); return true; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return false; }
    }
    public void Dispose() { if (Directory.Exists(DirectoryPath)) Directory.Delete(DirectoryPath, recursive: true); }
}

internal static class AtracPcmPipeline
{
    public static bool IsDsd(string path) => Path.GetExtension(path).Equals(".dsf", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".dff", StringComparison.OrdinalIgnoreCase);

    // Decode DSD only to float PCM. No ATRAC encoder is invoked by preprocessing.
    public static void DecodeDsdFloat(string input, string output, CancellationToken token, Action<string>? trace = null)
    {
        PortableAtracAudio.GuardDistinctPaths(input, output);
        string demuxer;
        using (var stream = File.OpenRead(input))
        {
            Span<byte> magic = stackalloc byte[4]; stream.ReadExactly(magic);
            if (!magic.SequenceEqual("DSD "u8) && !magic.SequenceEqual("FRM8"u8)) throw new InvalidDataException("Invalid DSF/DFF signature.");
            demuxer = magic.SequenceEqual("DSD "u8) ? "dsf" : "iff";
            if (demuxer == "iff") ValidateDffCompression(stream);
        }
        try
        {
            var decoded = PortableAtracAudio.RunTool(FfmpegDependency.Require(token), ["-nostdin", "-v", "warning", "-y", "-f", demuxer, "-i", input,
                "-map", "0:a:0", "-vn", "-af", "lowpass=f=30000,aresample=176400", "-c:a", "pcm_f32le", output], token, trace);
            if (!string.IsNullOrWhiteSpace(decoded.StandardError)) trace?.Invoke("FFMPEG_DIAGNOSTIC: " + decoded.StandardError);
            using var result = new WaveFileReader(output);
            if (result.Length <= 0 || result.WaveFormat.Channels is < 1 or > 2) throw new NotSupportedException("DSD decoding requires non-empty mono/stereo PCM. Multichannel downmix is not implicit.");
        }
        catch { PortableAtracAudio.DeleteOutput(output); throw; }
    }

    internal static void ValidateDffCompression(Stream stream)
    {
        stream.Position = 4;
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        ulong size = BinaryPrimitives.ReadUInt64BigEndian(header);
        if (size < 4 || size > (ulong)(stream.Length - 12) || !header[8..12].SequenceEqual("DSD "u8))
            throw new InvalidDataException("Invalid DSDIFF form header.");
        long end = 12 + (long)size;
        Span<byte> type = stackalloc byte[4];
        while (stream.Position + 12 <= end)
        {
            stream.ReadExactly(header);
            ulong length = BinaryPrimitives.ReadUInt64BigEndian(header[4..]);
            if (length > (ulong)(end - stream.Position)) throw new InvalidDataException("Truncated DFF chunk.");
            long next = stream.Position + (long)length;
            if (header[..4].SequenceEqual("PROP"u8) && length >= 4)
            {
                stream.ReadExactly(type);
                if (type.SequenceEqual("SND "u8))
                    while (stream.Position + 12 <= next)
                    {
                        stream.ReadExactly(header);
                        ulong propertyLength = BinaryPrimitives.ReadUInt64BigEndian(header[4..]);
                        if (propertyLength > (ulong)(next - stream.Position)) throw new InvalidDataException("Truncated DFF sound property.");
                        long propertyEnd = stream.Position + (long)propertyLength;
                        if (header[..4].SequenceEqual("CMPR"u8))
                        {
                            if (propertyLength < 4) throw new InvalidDataException("Invalid DFF compression property.");
                            stream.ReadExactly(type);
                            if (!type.SequenceEqual("DSD "u8))
                                throw new NotSupportedException("DST-compressed or other compressed DFF is not supported by this input path. Use uncompressed DSDIFF (DSD) or DSF.");
                            return;
                        }
                        stream.Position = propertyEnd + ((long)propertyLength & 1);
                    }
            }
            stream.Position = next + ((long)length & 1);
        }
        throw new InvalidDataException("DFF has no DSD compression property.");
    }


    public static void Normalize(string input, string output, int rate, bool requireStereo, CancellationToken token, Action<string>? trace = null)
        => NormalizeUsing(input, output, rate, requireStereo, token, trace, source => Path.GetExtension(source).Equals(".wav", StringComparison.OrdinalIgnoreCase)
            ? new WaveFileReader(source) : new MediaFoundationReader(source, new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = true }));

    internal static void NormalizeUsing(string input, string output, int rate, bool requireStereo, CancellationToken token, Action<string>? trace, Func<string, WaveStream> openReader)
    {
        PortableAtracAudio.GuardDistinctPaths(input, output);
        if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Output already exists: " + output);
        token.ThrowIfCancellationRequested();
        string staged = output + ".partial-" + Guid.NewGuid().ToString("N") + ".wav";
        using var session = IsDsd(input) ? new AudioWorkSession() : null;
        string source = input;
        try
        {
            if (session is not null)
            {
                source = session.NewPath(".wav");
                DecodeDsdFloat(input, source, token, trace);
            }
            try { NormalizeCore(source, staged, rate, requireStereo, token, trace, openReader); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception first)
            {
                token.ThrowIfCancellationRequested(); PortableAtracAudio.DeleteOutput(staged);
                trace?.Invoke("NAUDIO_FAILED: " + first);
                try { FfmpegToPcm(source, staged, rate, requireStereo, false, token, trace); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception second) { throw new AggregateException("NAudioとFFmpegの両方でPCM変換に失敗しました。", first, second); }
            }
            token.ThrowIfCancellationRequested();
            // Stage beside the destination so publishing needs no second full WAV copy.
            File.Move(staged, output, overwrite: false);
        }
        finally { PortableAtracAudio.DeleteOutput(staged); }
    }

    internal static void FfmpegToPcm(string input, string output, int? rate, bool requireStereo, bool allowMultichannel, CancellationToken token, Action<string>? trace = null)
    {
        token.ThrowIfCancellationRequested();
        string executable = FfmpegDependency.Require(token);
        var args = new List<string> { "-nostdin", "-v", "warning", "-y" };
        if (Path.GetExtension(input).Equals(".aea", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(input).Equals(".oma", StringComparison.OrdinalIgnoreCase)) {
            var info = PortableAtracAudio.Identify(input); args.AddRange(["-f", info.Kind == PortableAtracKind.Aea ? "aea" : "oma"]);
        }
        args.AddRange(["-i", input, "-map", "0:a:0", "-vn", "-af", "aresample=" + (rate.HasValue ? rate.Value + ":" : "") + "osf=s16:dither_method=triangular", "-c:a", "pcm_s16le", output]);
        trace?.Invoke("FFMPEG_FALLBACK: PCM16 / TPDF; sample rate=" + (rate?.ToString() ?? "source") + "; channels preserved");
        try {
            var result = PortableAtracAudio.RunTool(executable, args, token, trace);
            using var wave = new WaveFileReader(output); var format = wave.WaveFormat;
            if (wave.Length <= 0 || format.BitsPerSample != 16 || format.Encoding != WaveFormatEncoding.Pcm ||
                format.Channels < 1 || format.Channels > (allowMultichannel ? 8 : 2) || (requireStereo && format.Channels != 2) ||
                (rate.HasValue && format.SampleRate != rate.Value) || wave.Length % format.BlockAlign != 0)
                throw new InvalidDataException("FFmpeg output does not match required PCM format: " + format);
            if (!string.IsNullOrWhiteSpace(result.StandardError)) trace?.Invoke("FFMPEG_DIAGNOSTIC: " + result.StandardError);
            trace?.Invoke("FFMPEG_FALLBACK_SUCCEEDED: " + format);
        } catch { PortableAtracAudio.DeleteOutput(output); throw; }
    }

    internal static void PublishPcm(string staged, string destination, bool overwrite, CancellationToken token)
    {
        PortableAtracAudio.GuardDistinctPaths(staged, destination);
        string temporary = destination + ".partial-" + Guid.NewGuid().ToString("N");
        try {
            File.Copy(staged, temporary, false); token.ThrowIfCancellationRequested();
            if (overwrite && File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination, false);
        } finally { PortableAtracAudio.DeleteOutput(temporary); }
    }

    private static void NormalizeCore(string input, string output, int rate, bool requireStereo, CancellationToken token, Action<string>? trace, Func<string, WaveStream> openReader)
    {
        PortableAtracAudio.GuardDistinctPaths(input, output);
        try
        {
            using WaveStream reader = openReader(input);
            int channels = reader.WaveFormat.Channels;
            if (channels is < 1 or > 2 || (requireStereo && channels != 2)) throw new NotSupportedException("This encoder profile requires " + (requireStereo ? "stereo" : "mono or stereo") + ". Multichannel downmix is not implicit.");
            bool exact = reader.WaveFormat.Encoding == WaveFormatEncoding.Pcm && reader.WaveFormat.BitsPerSample == 16 && reader.WaveFormat.SampleRate == rate;
            trace?.Invoke($"PCM: {reader.WaveFormat} -> {rate} Hz / 16-bit / {channels} ch; dither={(exact ? "none (already PCM16)" : "TPDF")}");
            using (var writer = new WaveFileWriter(output, new WaveFormat(rate, 16, channels)))
            {
                if (exact)
                {
                    byte[] bytes = new byte[65536]; int read;
                    while ((read = reader.Read(bytes.AsSpan())) > 0) { token.ThrowIfCancellationRequested(); writer.Write(bytes, 0, read); }
                }
                else
                {
                    ISampleProvider samples = reader.ToSampleProvider();
                    if (samples.WaveFormat.SampleRate != rate) samples = new WdlResamplingSampleProvider(samples, rate);
                    float[] buffer = new float[8192]; byte[] bytes = new byte[buffer.Length * 2]; int read;
                    var random = new Random(0x41545241); // Independent triangular noise, reproducible diagnostics.
                    while ((read = samples.Read(buffer.AsSpan())) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        for (int i = 0; i < read; i++)
                        {
                            if (!float.IsFinite(buffer[i])) throw new InvalidDataException("Non-finite PCM sample.");
                            double value = buffer[i] * 32768.0 + random.NextDouble() - random.NextDouble();
                            short quantized = (short)Math.Clamp(Math.Round(value), short.MinValue, short.MaxValue);
                            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2, 2), quantized);
                        }
                        writer.Write(bytes, 0, read * 2);
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            PortableAtracAudio.ValidatePcm(output, rate, channels);
        }
        catch { PortableAtracAudio.DeleteOutput(output); throw; }
    }

    public static void Encode(string input, string destination, PortableAtracKind kind, CancellationToken token, Action<string>? trace = null)
    {
        if (File.Exists(destination)) throw new IOException("Output already exists: " + destination);
        if (!new[] { ".wav", ".flac", ".dsf", ".dff" }.Contains(Path.GetExtension(input).ToLowerInvariant()))
            throw new NotSupportedException("Single final encode accepts PCM WAV, FLAC, DSF or DFF sources only.");
        _ = AtracdencOptions.Current(kind == PortableAtracKind.Aea ? AtracdencMode.Atrac1 : AtracdencMode.Atrac3Plus);
        PortableAtracAudio.RequireEncoder();
        if (IsDsd(input) || kind == PortableAtracKind.WalkmanAtrac3Plus) FfmpegDependency.Require(token);
        using var session = new AudioWorkSession();
        string pcm = session.NewPath(".wav");
        string encoded = session.NewPath(kind == PortableAtracKind.Aea ? ".aea" : ".oma");
        Normalize(input, pcm, 44100, kind == PortableAtracKind.WalkmanAtrac3Plus, token, trace);
        trace?.Invoke("FINAL_ATRAC_ENCODE: 1");
        PortableAtracAudio.RunTool(PortableAtracAudio.RequireEncoder(), AtracdencOptions.Build(kind == PortableAtracKind.Aea ? AtracdencMode.Atrac1 : AtracdencMode.Atrac3Plus, pcm, encoded), token, trace);
        PortableAtracInfo encodedInfo = PortableAtracAudio.Identify(encoded);
        if (encodedInfo.Kind != kind || encodedInfo.SampleRate != 44100 ||
            (kind == PortableAtracKind.WalkmanAtrac3Plus && (encodedInfo.Channels != 2 || encodedInfo.BitRate != 352800)))
            throw new InvalidDataException("Encoder output does not match the selected codec/container/rate profile.");
        string validation = session.NewPath(".wav");
        PortableAtracAudio.DecodePreview(encoded, validation, token, trace);
        token.ThrowIfCancellationRequested();
        // Complete verified output is published only after success. Never overwrite a user file.
        string publication = destination + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(encoded, publication, overwrite: false);
            token.ThrowIfCancellationRequested();
            File.Move(publication, destination, overwrite: false);
        }
        finally { PortableAtracAudio.DeleteOutput(publication); }
    }
}
