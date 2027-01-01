using System.IO;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

// Keep the selected files separate from the preview's mutable InputJobs.
internal sealed class AudioConversionBatch
{
    internal readonly record struct Item(string Input, string Output, bool Overwrite);
    internal Item[] Items { get; }
    private readonly int? waveRate;

    private AudioConversionBatch(Item[] items, int? waveRate)
    {
        Items = items;
        this.waveRate = waveRate;
    }

    internal static AudioConversionBatch Single(string input, string output, int? waveRate)
    {
        PortableAtracAudio.GuardDistinctPaths(input, output);
        return new([new(input, output, File.Exists(output))], waveRate);
    }

    internal static AudioConversionBatch ForFolder(string[] inputs, string folder, string extension,
        int? waveRate, string suffix = "", bool preserveExisting = false)
    {
        ArgumentOutOfRangeException.ThrowIfZero(inputs.Length);
        var reserved = inputs.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextNumber = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var items = new Item[inputs.Length];
        string root = Path.GetFullPath(folder);
        for (int i = 0; i < inputs.Length; i++)
        {
            string stem = Path.GetFileNameWithoutExtension(inputs[i]) + suffix;
            int number = nextNumber.GetValueOrDefault(stem, 1);
            while (true)
            {
                string name = number == 1 ? stem : $"{stem} ({number})";
                number++;
                string path = Path.Combine(root, name + extension);
                if (!reserved.Add(path) || Directory.Exists(path)) continue;
                bool exists = File.Exists(path);
                if (exists && preserveExisting) continue;
                items[i] = new(inputs[i], path, exists);
                nextNumber[stem] = number;
                break;
            }
        }
        return new(items, waveRate);
    }

    internal bool Run(IProgress<int> progress, CancellationToken token)
    {
        string label = waveRate.HasValue ? "ATW" : "WTA";
        FormMain.DebugInfo($"[{label}] Dispatch. files={Items.Length}, sampleRate={waveRate}, backend=NAudio");
        progress.Report(0);
        // Stage on the destination volume. Nothing is replaced until all decoders
        // have succeeded, and final moves never copy audio on the UI thread.
        string folder = Path.GetDirectoryName(Path.GetFullPath(Items[0].Output))!;
        Directory.CreateDirectory(folder);
        var staged = new List<string>(Items.Length);
        int published = 0;
        try
        {
            foreach (var item in Items)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(folder, $".atrac-{Guid.NewGuid():N}{Path.GetExtension(item.Output)}");
                staged.Add(path);
                FormMain.DebugInfo($"[{label}] File started. index={staged.Count}/{Items.Length}, input={item.Input}, output={item.Output}");
                if (waveRate.HasValue)
                    ManagedAudioConverter.DecodeStagedWave(item.Input, path, waveRate, token);
                else
                    ManagedAudioConverter.EncodeWave(item.Input, path, token);

                if (new FileInfo(path).Length == 0) throw new InvalidDataException("Empty audio output: " + item.Output);
                progress.Report(staged.Count);
                FormMain.DebugInfo($"[{label}] File completed. index={staged.Count}/{Items.Length}, output={item.Output}");
            }

            // Another process may have created a later target while conversion ran.
            // Check the whole batch before replacing even the first confirmed output.
            foreach (var item in Items)
            {
                token.ThrowIfCancellationRequested();
                if (item.Overwrite ? Directory.Exists(item.Output) : Path.Exists(item.Output))
                    throw new IOException($"Output path is already in use: {item.Output}");
            }
            token.ThrowIfCancellationRequested();
            for (; published < Items.Length; published++)
                File.Move(staged[published], Items[published].Output, Items[published].Overwrite);
            FormMain.DebugInfo($"[{label}] Conversion completed. files={Items.Length}");
            return true;
        }
        finally
        {
            for (int i = published; i < staged.Count; i++)
            {
                string path = staged[i];
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    FormMain.DebugWarn($"[{label}] Could not remove staged file. path={path}, error={ex.Message}");
                }
            }
        }
    }

    internal static int SampleRate(Constants.WTAType method) => method switch
    {
        Constants.WTAType.Hz8000 => 8000,
        Constants.WTAType.Hz12000 => 12000,
        Constants.WTAType.Hz16000 => 16000,
        Constants.WTAType.Hz24000 => 24000,
        Constants.WTAType.Hz32000 => 32000,
        Constants.WTAType.Hz48000 => 48000,
        _ => 44100
    };
}
