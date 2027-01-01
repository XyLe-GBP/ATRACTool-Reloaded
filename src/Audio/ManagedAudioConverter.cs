using Concentus;
using Concentus.Oggfile;
using Concentus.Structs;
using NAudio.MediaFoundation;
using NAudio.Vorbis;
using NAudio.Wave;
using OggVorbisEncoder;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.Versioning;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace ATRACTool_Reloaded
{
    internal static class ManagedAudioConverter
    {
        private const int EncodingSampleRate = 44100;
        private const int LossyBitRate = 192000;
        private const int StreamBufferSize = 64 * 1024;
        private const int VorbisFramesPerBlock = 4096;

        public static void DecodeToWave(string inputPath, string outputPath, int? targetSampleRate, CancellationToken cancellationToken)
            => DecodeToWaveUsing(inputPath, outputPath, targetSampleRate, cancellationToken, DecodeToWaveCore);

        internal static void DecodeToWaveUsing(string inputPath, string outputPath, int? targetSampleRate, CancellationToken token,
            Action<string, string, int?, CancellationToken> managedDecode)
        {
            PortableAtracAudio.GuardDistinctPaths(inputPath, outputPath); token.ThrowIfCancellationRequested();
            string? parent = Path.GetDirectoryName(Path.GetFullPath(outputPath)); Directory.CreateDirectory(parent!);
            using var session = new AudioWorkSession(); string staged = session.NewPath(".wav");
            DecodeStagedWave(inputPath, staged, targetSampleRate, token, managedDecode);
            AtracPcmPipeline.PublishPcm(staged, outputPath, true, token);
        }

        // The batch already owns an unpublished path on the destination volume.
        internal static void DecodeStagedWave(string inputPath, string staged, int? targetSampleRate,
            CancellationToken token, Action<string, string, int?, CancellationToken>? managedDecode = null)
        {
            PortableAtracAudio.GuardDistinctPaths(inputPath, staged);
            token.ThrowIfCancellationRequested();
            managedDecode ??= DecodeToWaveCore;
            try { managedDecode(inputPath, staged, targetSampleRate, token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception first) when (!AtracPcmPipeline.IsDsd(inputPath))
            {
                token.ThrowIfCancellationRequested(); PortableAtracAudio.DeleteOutput(staged);
                FormMain.DebugWarn("NAUDIO_FAILED: " + first);
                try { AtracPcmPipeline.FfmpegToPcm(inputPath, staged, targetSampleRate, false, true, token, FormMain.DebugInfo); }
                catch (OperationCanceledException) { throw; }
                catch (Exception second) { throw new AggregateException("NAudioとFFmpegの両方でWAV変換に失敗しました。", first, second); }
            }
            using (var wave = new WaveFileReader(staged)) {
                if (wave.Length <= 0 || wave.WaveFormat.BitsPerSample != 16 || wave.WaveFormat.Encoding != WaveFormatEncoding.Pcm ||
                    wave.WaveFormat.Channels is < 1 or > 8 || (targetSampleRate.HasValue && wave.WaveFormat.SampleRate != targetSampleRate.Value))
                    throw new InvalidDataException("Invalid decoded PCM WAV.");
            }
        }

        private static void DecodeToWaveCore(
            string inputPath,
            string outputPath,
            int? targetSampleRate,
            CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
            ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
            cancellationToken.ThrowIfCancellationRequested();

            PrepareOutputPath(outputPath);

            try
            {
                if (string.Equals(Path.GetExtension(inputPath), ".opus", StringComparison.OrdinalIgnoreCase))
                {
                    DecodeOpusToWave(inputPath, outputPath, targetSampleRate, cancellationToken);
                    return;
                }

                if (AtracPcmPipeline.IsDsd(inputPath))
                {
                    AtracPcmPipeline.Normalize(inputPath, outputPath, targetSampleRate ?? 44100, false, cancellationToken);
                    return;
                }

                if (Path.GetExtension(inputPath).ToUpperInvariant() is ".OMA" or ".OMG" &&
                    !IsPcmWave(inputPath) && File.Exists(Common.Generic.Walkman_TraConv))
                {
                    using var session = new AudioWorkSession();
                    string decoded = session.NewPath(".wav");
                    PortableAtracAudio.RunTool(Common.Generic.Walkman_TraConv,
                        ["--Convert", "--FileType", "WAV", "--Output", decoded, inputPath],
                        cancellationToken, FormMain.DebugInfo);
                    DecodeToWaveCore(decoded, outputPath, targetSampleRate, cancellationToken);
                    return;
                }

                using WaveStream reader = OpenAudioReader(inputPath);
                int outputSampleRate = targetSampleRate ?? reader.WaveFormat.SampleRate;
                ValidateWaveFormat(reader.WaveFormat, outputSampleRate);

                var source = StandardPcmSource(reader);
                if (source.WaveFormat.Encoding == WaveFormatEncoding.Pcm && source.WaveFormat.BitsPerSample == 16 &&
                    source.WaveFormat.SampleRate == outputSampleRate)
                {
                    WriteWaveFile(outputPath, new ProgressWaveProvider(source, reader.TotalTime, inputPath), cancellationToken);
                    return;
                }

                using var resampler = CreatePcmResampler(source, outputSampleRate);
                WriteWaveFile(outputPath, new ProgressWaveProvider(resampler, reader.TotalTime, inputPath), cancellationToken);
            }
            catch
            {
                TryDelete(outputPath);
                throw;
            }
        }

        public static void EncodeWave(
            string inputPath,
            string outputPath,
            CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
            ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
            cancellationToken.ThrowIfCancellationRequested();

            PortableAtracAudio.GuardDistinctPaths(inputPath, outputPath);
            PrepareOutputPath(outputPath);

            try
            {
                using var reader = new WaveFileReader(inputPath);
                ValidateWaveFormat(reader.WaveFormat, EncodingSampleRate);

                if (string.Equals(Path.GetExtension(outputPath), ".alac", StringComparison.OrdinalIgnoreCase))
                {
                    if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063))
                    {
                        throw new NotSupportedException("ALAC encoding requires Windows 10 Creators Update or later.");
                    }

                    EncodeAlac(inputPath, outputPath, reader.WaveFormat, cancellationToken);
                    return;
                }

                using var resampler = CreatePcmResampler(StandardPcmSource(reader), EncodingSampleRate);
                var cancellableSource = new CancellationWaveProvider(
                    new ProgressWaveProvider(resampler, reader.TotalTime, inputPath), cancellationToken);

                switch (Path.GetExtension(outputPath).ToUpperInvariant())
                {
                    case ".M4A":
                    case ".AAC":
                        MediaFoundationEncoder.EncodeToAac(cancellableSource, outputPath, LossyBitRate);
                        break;
                    case ".AIFF":
                    case ".AIF":
                        WriteAiffFile(outputPath, cancellableSource, cancellationToken);
                        break;
                    case ".FLAC":
                        MediaFoundationEncoder.EncodeToFlac(cancellableSource, outputPath);
                        break;
                    case ".MP3":
                        MediaFoundationEncoder.EncodeToMp3(cancellableSource, outputPath, LossyBitRate);
                        break;
                    case ".WAV":
                        WriteWaveFile(outputPath, cancellableSource, cancellationToken);
                        break;
                    case ".OGG":
                        EncodeVorbis(cancellableSource, outputPath, cancellationToken);
                        break;
                    default:
                        throw new NotSupportedException($"Unsupported output format: {Path.GetExtension(outputPath)}");
                }

                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                TryDelete(outputPath);
                throw;
            }
        }

        internal static bool IsPcmWave(string inputPath)
        {
            using var stream = File.OpenRead(inputPath);
            Span<byte> header = stackalloc byte[12];
            if (stream.ReadAtLeast(header, header.Length, false) != header.Length ||
                !header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8))
                return false;

            stream.Position = 0;
            using var wave = new WaveFileReader(stream);
            return StandardPcmSource(wave).WaveFormat.Encoding is WaveFormatEncoding.Pcm or WaveFormatEncoding.IeeeFloat;
        }

        private static WaveStream OpenAudioReader(string inputPath)
        {
            return Path.GetExtension(inputPath).ToUpperInvariant() switch
            {
                ".WAV" => new WaveFileReader(inputPath),
                ".OMA" or ".OMG" when IsPcmWave(inputPath) => new WaveFileReader(inputPath),
                ".AIF" or ".AIFF" => new AiffFileReader(inputPath),
                ".OGG" => new VorbisWaveReader(inputPath),
                _ => new MediaFoundationReader(inputPath),
            };
        }

        // MediaFoundationResampler rejects WAVE_FORMAT_EXTENSIBLE even when
        // its payload is ordinary interleaved PCM or IEEE float.
        private static IWaveProvider StandardPcmSource(IWaveProvider source)
        {
            var ext = source.WaveFormat;
            if (ext.Encoding != WaveFormatEncoding.Extensible) return source;
            // WaveFileReader may expose the 22-byte extension as raw data:
            // valid bits (2), channel mask (4), then the subformat GUID (16).
            Guid subtype = ext switch
            {
                WaveFormatExtensible formatInfo => formatInfo.SubFormat,
                WaveFormatExtraData extra when extra.ExtraSize >= 22 && extra.ExtraData.Length >= 22
                    => new Guid(extra.ExtraData.AsSpan(6, 16)),
                _ => throw new InvalidDataException("Incomplete WAVE_FORMAT_EXTENSIBLE header.")
            };
            WaveFormat format;
            if (subtype == AudioMediaSubtypes.MEDIASUBTYPE_PCM && ext.BitsPerSample is 8 or 16 or 24 or 32)
                format = new WaveFormat(ext.SampleRate, ext.BitsPerSample, ext.Channels);
            else if (subtype == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT && ext.BitsPerSample == 32)
                format = WaveFormat.CreateIeeeFloatWaveFormat(ext.SampleRate, ext.Channels);
            else
                throw new NotSupportedException($"Unsupported extensible WAV format: {subtype}, {ext.BitsPerSample} bits");
            if (format.BlockAlign != ext.BlockAlign)
                throw new InvalidDataException("Invalid extensible WAV block alignment.");
            return new StandardWaveProvider(source, format);
        }

        private sealed class StandardWaveProvider(IWaveProvider source, WaveFormat format) : IWaveProvider
        {
            public WaveFormat WaveFormat => format;
            public int Read(byte[] buffer, int offset, int count) => source.Read(buffer.AsSpan(offset, count));
            public int Read(Span<byte> buffer) => source.Read(buffer);
        }

        private static MediaFoundationResampler CreatePcmResampler(IWaveProvider source, int sampleRate)
        {
            var outputFormat = new WaveFormat(sampleRate, 16, source.WaveFormat.Channels);
            return new MediaFoundationResampler(source, outputFormat)
            {
                ResamplerQuality = 60,
            };
        }

        private static void WriteWaveFile(
            string outputPath,
            IWaveProvider source,
            CancellationToken cancellationToken)
        {
            using var writer = new WaveFileWriter(outputPath, source.WaveFormat);
            CopyProvider(source, writer, cancellationToken);
        }

        private static void WriteAiffFile(
            string outputPath,
            IWaveProvider source,
            CancellationToken cancellationToken)
        {
            using var writer = new AiffFileWriter(outputPath, source.WaveFormat);
            CopyProvider(source, writer, cancellationToken);
        }

        private static void CopyProvider(
            IWaveProvider source,
            Stream destination,
            CancellationToken cancellationToken)
        {
            int readSize = StreamBufferSize - StreamBufferSize % source.WaveFormat.BlockAlign;
            byte[] buffer = ArrayPool<byte>.Shared.Rent(StreamBufferSize);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int read = source.Read(buffer.AsSpan(0, readSize));
                    if (read <= 0)
                    {
                        break;
                    }

                    destination.Write(buffer, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private static void EncodeVorbis(
            IWaveProvider source,
            string outputPath,
            CancellationToken cancellationToken)
        {
            int channels = source.WaveFormat.Channels;
            int sampleRate = source.WaveFormat.SampleRate;
            var info = VorbisInfo.InitVariableBitRate(channels, sampleRate, 0.5f);
            var oggStream = new OggStream(Random.Shared.Next());

            var comments = new Comments();
            comments.AddTag("ENCODER", "ATRACTool Reloaded");
            oggStream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
            oggStream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(comments));
            oggStream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));

            using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
            FlushVorbisPages(oggStream, output, true);

            var processingState = ProcessingState.Create(info);
            ISampleProvider sampleProvider = source.ToSampleProvider();
            float[] interleaved = ArrayPool<float>.Shared.Rent(VorbisFramesPerBlock * channels);
            float[][] channelSamples = new float[channels][];
            for (int channel = 0; channel < channels; channel++)
            {
                channelSamples[channel] = new float[VorbisFramesPerBlock];
            }

            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int samplesRead = sampleProvider.Read(
                        interleaved.AsSpan(0, VorbisFramesPerBlock * channels));
                    if (samplesRead <= 0)
                    {
                        break;
                    }

                    int framesRead = samplesRead / channels;
                    for (int frame = 0; frame < framesRead; frame++)
                    {
                        int sourceOffset = frame * channels;
                        for (int channel = 0; channel < channels; channel++)
                        {
                            channelSamples[channel][frame] = interleaved[sourceOffset + channel];
                        }
                    }

                    processingState.WriteData(channelSamples, framesRead, 0);
                    FlushVorbisPackets(processingState, oggStream, output);
                }

                processingState.WriteEndOfStream();
                FlushVorbisPackets(processingState, oggStream, output);
                FlushVorbisPages(oggStream, output, true);
            }
            finally
            {
                ArrayPool<float>.Shared.Return(interleaved);
            }
        }

        private static void FlushVorbisPackets(
            ProcessingState processingState,
            OggStream oggStream,
            Stream output)
        {
            while (!oggStream.Finished && processingState.PacketOut(out OggPacket packet))
            {
                oggStream.PacketIn(packet);
                FlushVorbisPages(oggStream, output, false);
            }
        }

        private static void FlushVorbisPages(OggStream oggStream, Stream output, bool force)
        {
            while (oggStream.PageOut(out OggPage page, force))
            {
                output.Write(page.Header, 0, page.Header.Length);
                output.Write(page.Body, 0, page.Body.Length);
            }
        }

        [SupportedOSPlatform("windows10.0.15063")]
        private static void EncodeAlac(
            string inputPath,
            string outputPath,
            WaveFormat sourceFormat,
            CancellationToken cancellationToken)
        {
            string m4aPath = Path.ChangeExtension(outputPath, ".m4a");
            if (string.Equals(m4aPath, outputPath, StringComparison.OrdinalIgnoreCase))
            {
                m4aPath = outputPath + ".m4a";
            }

            TryDelete(m4aPath);
            try
            {
                using (File.Create(m4aPath))
                {
                }

                StorageFile sourceFile = StorageFile
                    .GetFileFromPathAsync(Path.GetFullPath(inputPath))
                    .AsTask(cancellationToken)
                    .GetAwaiter()
                    .GetResult();
                StorageFile destinationFile = StorageFile
                    .GetFileFromPathAsync(Path.GetFullPath(m4aPath))
                    .AsTask(cancellationToken)
                    .GetAwaiter()
                    .GetResult();

                MediaEncodingProfile profile = MediaEncodingProfile.CreateAlac(AudioEncodingQuality.High);
                profile.Audio.SampleRate = EncodingSampleRate;
                profile.Audio.ChannelCount = (uint)sourceFormat.Channels;
                profile.Audio.BitsPerSample = 16;

                var transcoder = new MediaTranscoder();
                PrepareTranscodeResult preparation = transcoder
                    .PrepareFileTranscodeAsync(sourceFile, destinationFile, profile)
                    .AsTask(cancellationToken)
                    .GetAwaiter()
                    .GetResult();

                if (!preparation.CanTranscode)
                {
                    throw new NotSupportedException($"Windows MediaTranscoder rejected ALAC encoding: {preparation.FailureReason}");
                }

                preparation
                    .TranscodeAsync()
                    .AsTask(cancellationToken)
                    .GetAwaiter()
                    .GetResult();
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(m4aPath, outputPath, true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new NotSupportedException(
                    "ALAC encoding could not be initialized by Windows Media Foundation.",
                    ex);
            }
            finally
            {
                TryDelete(m4aPath);
            }
        }

        private static void DecodeOpusToWave(
            string inputPath,
            string outputPath,
            int? targetSampleRate,
            CancellationToken cancellationToken)
        {
            const int opusSampleRate = 48000;
            OpusHeader opusHeader = ReadOpusHeader(inputPath);
            int channels = opusHeader.Channels;
            int outputSampleRate = targetSampleRate ?? opusSampleRate;
            string decodedPath = outputSampleRate == opusSampleRate
                ? outputPath
                : outputPath + ".opus-decoded.wav";

            TryDelete(decodedPath);
            try
            {
                using (var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var writer = new WaveFileWriter(decodedPath, new WaveFormat(opusSampleRate, 16, channels)))
                {
                    if (channels <= 2)
                    {
                        var decoder = OpusCodecFactory.CreateDecoder(opusSampleRate, channels);
                        var oggReader = new OpusOggReadStream(decoder, input);
                        long decoded = 0;

                        while (oggReader.HasNextPacket)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            short[]? samples = oggReader.DecodeNextPacket();
                            if (samples == null)
                            {
                                if (!string.IsNullOrWhiteSpace(oggReader.LastError))
                                {
                                    throw new InvalidDataException(oggReader.LastError);
                                }
                                break;
                            }

                            WriteOpusFrames(writer, opusHeader, samples, samples.Length / channels, ref decoded);
                        }

                        if (decoded == 0 && !string.IsNullOrWhiteSpace(oggReader.LastError))
                        {
                            throw new InvalidDataException(oggReader.LastError);
                        }
                    }
                    else
                    {
                        DecodeMultichannelOpus(input, writer, opusHeader, cancellationToken);
                    }
                }

                if (outputSampleRate != opusSampleRate)
                {
                    using var decodedReader = new WaveFileReader(decodedPath);
                    using var resampler = CreatePcmResampler(decodedReader, outputSampleRate);
                    WriteWaveFile(outputPath, resampler, cancellationToken);
                }
            }
            finally
            {
                if (!string.Equals(decodedPath, outputPath, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(decodedPath);
                }
            }
        }

        private static void DecodeMultichannelOpus(
            Stream input,
            WaveFileWriter writer,
            OpusHeader header,
            CancellationToken cancellationToken)
        {
            const int opusSampleRate = 48000;
            var decoder = OpusCodecFactory.CreateMultiStreamDecoder(
                opusSampleRate,
                header.Channels,
                header.StreamCount,
                header.CoupledStreamCount,
                header.Mapping);

            // The Ogg reader handles page framing and skips OpusHead/OpusTags. Its
            // single-stream decoder is not used when raw packets are requested.
            var packetReaderDecoder = OpusCodecFactory.CreateDecoder(opusSampleRate, 2);
            var oggReader = new OpusOggReadStream(packetReaderDecoder, input);
            short[] buffer = ArrayPool<short>.Shared.Rent(5760 * header.Channels);
            long framesWritten = 0;

            try
            {
                while (oggReader.HasNextPacket)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    byte[]? packet = oggReader.ReadNextRawPacket();
                    if (packet == null)
                    {
                        if (!string.IsNullOrWhiteSpace(oggReader.LastError))
                        {
                            throw new InvalidDataException(oggReader.LastError);
                        }
                        break;
                    }

                    int frameSize = OpusPacketInfo.GetNumSamples(packet, opusSampleRate);
                    int decodedFrames = decoder.DecodeMultistream(
                        packet,
                        buffer.AsSpan(0, frameSize * header.Channels),
                        frameSize,
                        false);
                    WriteOpusFrames(writer, header, buffer, decodedFrames, ref framesWritten);
                }

                if (framesWritten == 0)
                {
                    throw new InvalidDataException("The Opus stream did not contain any audio packets.");
                }
            }
            finally
            {
                ArrayPool<short>.Shared.Return(buffer);
            }
        }

        private static void WriteOpusFrames(WaveFileWriter writer, OpusHeader header, short[] buffer,
            int frames, ref long decoded)
        {
            // Opus uses a 48 kHz timebase per channel. Discard encoder lookahead
            // and the padding in the last packet before resampling.
            int skip = (int)Math.Clamp(header.PreSkip - decoded, 0, frames);
            int end = (int)Math.Clamp(header.EndGranule - decoded, 0, frames);
            if (end > skip)
                writer.WriteSamples(buffer, skip * header.Channels, (end - skip) * header.Channels);
            decoded += frames;
        }

        private static long ReadOpusEnd(FileStream stream, uint serial, int preSkip)
        {
            const int maxPageSize = 27 + 255 + 255 * 255;
            int size = (int)Math.Min(stream.Length, maxPageSize);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                stream.Position = stream.Length - size;
                Span<byte> tail = buffer.AsSpan(0, size);
                stream.ReadExactly(tail);
                for (int i = size - 27; i >= 0; i--)
                {
                    var page = tail[i..];
                    if (!page[..5].SequenceEqual("OggS\0"u8) || (page[5] & 4) == 0 ||
                        BinaryPrimitives.ReadUInt32LittleEndian(page[14..]) != serial) continue;
                    int segments = page[26];
                    int length = 27 + segments;
                    if (length > page.Length) continue;
                    foreach (byte bytes in page.Slice(27, segments)) length += bytes;
                    long end = BinaryPrimitives.ReadInt64LittleEndian(page[6..]);
                    if (length == page.Length && end > preSkip) return end;
                }
                return long.MaxValue; // Unknown end: do not truncate audio.
            }
            finally { ArrayPool<byte>.Shared.Return(buffer); }
        }

        private static OpusHeader ReadOpusHeader(string inputPath)
        {
            const int maximumHeaderSearchLength = 64 * 1024;
            byte[] buffer = ArrayPool<byte>.Shared.Rent(maximumHeaderSearchLength);
            try
            {
                using var stream = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                int read = stream.Read(buffer, 0, maximumHeaderSearchLength);
                ReadOnlySpan<byte> data = buffer.AsSpan(0, read);
                int opusHeadOffset = data.IndexOf("OpusHead"u8);
                if (opusHeadOffset < 0 || opusHeadOffset + 18 >= data.Length)
                {
                    throw new InvalidDataException("The OpusHead packet could not be found.");
                }

                int channels = data[opusHeadOffset + 9];
                if (channels is < 1 or > 8)
                {
                    throw new InvalidDataException($"Unsupported Opus channel count: {channels}");
                }

                int preSkip = BinaryPrimitives.ReadUInt16LittleEndian(data[(opusHeadOffset + 10)..]);
                long endGranule = data.Length >= 27 && data.StartsWith("OggS"u8)
                    ? ReadOpusEnd(stream, BinaryPrimitives.ReadUInt32LittleEndian(data[14..]), preSkip)
                    : long.MaxValue;
                int mappingFamily = data[opusHeadOffset + 18];
                if (mappingFamily == 0)
                {
                    if (channels > 2)
                    {
                        throw new InvalidDataException("Opus mapping family 0 only supports mono or stereo audio.");
                    }

                    return new OpusHeader(
                        channels,
                        1,
                        channels - 1,
                        channels == 1 ? [0] : [0, 1], preSkip, endGranule);
                }

                int mappingOffset = opusHeadOffset + 21;
                if (mappingOffset + channels > data.Length)
                {
                    throw new InvalidDataException("The OpusHead channel mapping is incomplete.");
                }

                int streamCount = data[opusHeadOffset + 19];
                int coupledStreamCount = data[opusHeadOffset + 20];
                if (streamCount < 1 || coupledStreamCount > streamCount)
                {
                    throw new InvalidDataException("The OpusHead stream mapping is invalid.");
                }

                byte[] mapping = data.Slice(mappingOffset, channels).ToArray();
                return new OpusHeader(channels, streamCount, coupledStreamCount, mapping, preSkip, endGranule);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private sealed record OpusHeader(
            int Channels,
            int StreamCount,
            int CoupledStreamCount,
            byte[] Mapping, int PreSkip, long EndGranule);

        private static void ValidateWaveFormat(WaveFormat sourceFormat, int outputSampleRate)
        {
            if (sourceFormat.Channels is < 1 or > 8)
            {
                throw new NotSupportedException($"Unsupported channel count: {sourceFormat.Channels}");
            }

            if (outputSampleRate <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(outputSampleRate));
            }
        }

        private static void PrepareOutputPath(string outputPath)
        {
            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            TryDelete(outputPath);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        // Report PCM consumption in coarse steps without changing the audio or
        // treating encoder input exhaustion as successful output publication.
        private sealed class ProgressWaveProvider : IWaveProvider
        {
            private readonly IWaveProvider source;
            private readonly double expectedBytes;
            private readonly string name;
            private long bytesRead;
            private int lastStep;

            internal ProgressWaveProvider(IWaveProvider source, TimeSpan duration, string path)
            {
                this.source = source;
                expectedBytes = duration.TotalSeconds * source.WaveFormat.AverageBytesPerSecond;
                name = Path.GetFileName(path);
                FormMain.DebugInfo($"[Audio] Processing {name}: 0%");
            }

            public WaveFormat WaveFormat => source.WaveFormat;
            public int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
            public int Read(Span<byte> buffer)
            {
                int read = source.Read(buffer);
                bytesRead += read;
                if (expectedBytes > 0)
                {
                    int step = (int)Math.Min(9, bytesRead / expectedBytes * 10);
                    if (step > lastStep)
                    {
                        lastStep = step;
                        FormMain.DebugInfo($"[Audio] Processing {name}: {step * 10}%");
                    }
                }
                return read;
            }
        }

        private sealed class CancellationWaveProvider : IWaveProvider
        {
            private readonly IWaveProvider source;
            private readonly CancellationToken cancellationToken;

            public CancellationWaveProvider(IWaveProvider source, CancellationToken cancellationToken)
            {
                this.source = source;
                this.cancellationToken = cancellationToken;
            }

            public WaveFormat WaveFormat => source.WaveFormat;

            public int Read(byte[] buffer, int offset, int count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return source.Read(buffer.AsSpan(offset, count));
            }

            public int Read(Span<byte> buffer)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return source.Read(buffer);
            }
        }
    }
}
