using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Globalization;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded;

internal sealed record PlaylistDevice(string Id, string Name)
{
    public override string ToString() => Name;
}

internal static class PlaylistPlayback
{
    internal const string DeviceKey = "Playlist_OutputDeviceId";
    internal const string DeviceNameKey = "Playlist_OutputDeviceName";
    internal const string RepeatKey = "Playlist_RepeatAll";

    internal static string Text(string ja, string en, string zh) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
    { "ja" => ja, "zh" => zh, _ => en };

    internal static PlaylistDevice[] Devices()
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<PlaylistDevice>();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (device) result.Add(new(device.ID, device.FriendlyName));
        }
        return result.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    // Keep the legacy WaveOut path when no device is selected. Explicit selections
    // use a stable endpoint ID and shared WASAPI, never a changeable device number.
    internal static IWavePlayer Initialize(WaveStream reader, string deviceId, out string? notice,
        Func<string, IWavePlayer>? selectedFactory = null, Func<IWavePlayer>? defaultFactory = null)
        => InitializeWithSource(reader, reader, deviceId, out notice, selectedFactory, defaultFactory);

    internal static IWavePlayer InitializeWithSource(WaveStream reader, IWaveProvider source, string deviceId, out string? notice,
        Func<string, IWavePlayer>? selectedFactory = null, Func<IWavePlayer>? defaultFactory = null)
    {
        notice = null;
        defaultFactory ??= () => new WaveOut();
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            IWavePlayer? selected = null;
            long position = reader.Position;
            try
            {
                selected = (selectedFactory ?? CreateSelected)(deviceId);
                selected.Init(source);
                return selected;
            }
            catch (Exception ex)
            {
                try { selected?.Dispose(); }
                catch (Exception cleanup) { FormMain.DebugWarn("[Playlist device cleanup] " + cleanup.Message); }
                reader.Position = position;
                FormMain.DebugWarn("[Playlist device fallback] " + ex.Message);
                notice = Text("指定した出力デバイスを使用できないため、既定の出力を使用します。",
                    "The selected output device is unavailable. Using the default output.",
                    "所选输出设备不可用，正在使用默认输出设备。");
            }
        }
        IWavePlayer fallback = defaultFactory();
        try { fallback.Init(source); return fallback; }
        catch { fallback.Dispose(); throw; }
    }

    private static IWavePlayer CreateSelected(string id)
    {
        using var enumerator = new MMDeviceEnumerator();
        MMDevice device = enumerator.GetDevice(id);
        try
        {
            if (device.State != DeviceState.Active) throw new InvalidOperationException("Audio endpoint is not active.");
            return new OwnedOutput(new WasapiPlayerBuilder().WithDevice(device).WithSharedMode().WithEventSync().WithLatency(100).Build(), device);
        }
        catch { device.Dispose(); throw; }
    }

    private sealed class OwnedOutput(IWavePlayer player, IDisposable device) : IWavePlayer
    {
        private bool disposed;
        public float Volume { get => player.Volume; set => player.Volume = value; }
        public PlaybackState PlaybackState => player.PlaybackState;
        public WaveFormat OutputWaveFormat => player.OutputWaveFormat;
        public event EventHandler<StoppedEventArgs>? PlaybackStopped { add => player.PlaybackStopped += value; remove => player.PlaybackStopped -= value; }
        public void Init(IWaveProvider provider) => player.Init(provider);
        public void Play() => player.Play();
        public void Pause() => player.Pause();
        public void Stop() => player.Stop();
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { player.Dispose(); } finally { device.Dispose(); }
        }
    }

    internal static int NextAfterEnd(int index, int count, bool repeatAll) =>
        count <= 0 || index < 0 || index >= count ? -1 : index + 1 < count ? index + 1 : repeatAll ? 0 : -1;
}
