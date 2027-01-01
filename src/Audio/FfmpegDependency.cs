using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATRACTool_Reloaded;

internal sealed record FfmpegInstall(string Owner, string PackageHash, string ExecutableHash, string Version, string Source);
internal static class FfmpegDependency
{
    internal const string Site = "https://www.gyan.dev/ffmpeg/builds/";
    internal const string Package = "ffmpeg-release-essentials.zip";
    private const string Owner = "ATRACTool-Reloaded";
    private const long MaxDownload = 256L * 1024 * 1024, MaxExpanded = 768L * 1024 * 1024;
    private static readonly SemaphoreSlim downloadGate = new(1, 1);
    private static readonly object validationLock = new();
    private static readonly Dictionary<string, string> validated = new(StringComparer.OrdinalIgnoreCase);
    internal static string Root => Path.Combine(AppContext.BaseDirectory, "res", "ffmpeg");
    internal static bool IsHash(string? value) => value is not null && Regex.IsMatch(value, "\\A[0-9a-f]{64}\\z");

    internal static FfmpegInstall? ReadInstall(string root)
    {
        string pointer = Path.Combine(root, "current.json");
        if (!File.Exists(pointer)) return null;
        NoLinks(root); NoLinkedFile(pointer);
        if (new FileInfo(pointer).Length > 16384) throw new InvalidDataException("Invalid FFmpeg installation record.");
        var info = JsonSerializer.Deserialize<FfmpegInstall>(File.ReadAllText(pointer));
        if (info is null || info.Owner != Owner || !IsHash(info.PackageHash) || !IsHash(info.ExecutableHash))
            throw new InvalidDataException("Unrecognized FFmpeg installation record; no files were replaced.");
        return info;
    }
    internal static string? ManagedPath(string root)
    {
        var info = ReadInstall(root);
        if (info is null) return null;
        string path = Path.Combine(root, info.PackageHash, "ffmpeg.exe");
        NoLinks(Path.GetDirectoryName(path)!); NoLinkedFile(path);
        if (!File.Exists(path)) throw new FfmpegMissingException("Downloaded FFmpeg is missing. Use Tools → FFmpeg download to repair it.", path);
        return path;
    }
    public static string Resolve()
    {
        string? managed = ManagedPath(Root);
        if (managed is not null) return managed;
        string bundled = Path.Combine(AppContext.BaseDirectory, "res", "ffmpeg.exe");
        if (File.Exists(bundled)) return bundled;
        string? configured = Environment.GetEnvironmentVariable("ATRACTOOL_FFMPEG");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (Path.IsPathFullyQualified(configured) && File.Exists(configured)) return configured;
            throw new FfmpegMissingException("ATRACTOOL_FFMPEG must name an existing absolute ffmpeg.exe path.", configured);
        }
        foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string dir = part.Trim().Trim('"');
            if (Path.IsPathFullyQualified(dir) && File.Exists(Path.Combine(dir, "ffmpeg.exe"))) return Path.Combine(dir, "ffmpeg.exe");
        }
        throw new FfmpegMissingException("FFmpeg is required. Open Tools → FFmpeg download (gyan.dev). No download occurs automatically.");
    }
    public static string Require(CancellationToken token = default)
    {
        string path = Resolve();
        var file = new FileInfo(path);
        string key = path + "|" + file.Length + "|" + file.LastWriteTimeUtc.Ticks;
        lock (validationLock) if (validated.ContainsKey(key)) return path;
        var info = ReadInstall(Root);
        if (info is not null && path.Equals(ManagedPath(Root), StringComparison.OrdinalIgnoreCase) && Hash(path) != info.ExecutableHash)
            throw new InvalidDataException("Downloaded FFmpeg checksum changed. Use Tools to repair it before processing audio.");
        ValidateExecutable(path, token);
        lock (validationLock) validated[key] = path;
        return path;
    }
    internal static string ValidateExecutable(string path, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        string version, decoders;
        try
        {
            version = PortableAtracAudio.RunTool(path, ["-version"], timeout.Token).StandardOutput;
            if (!version.StartsWith("ffmpeg version ", StringComparison.Ordinal)) throw new InvalidDataException("The selected executable is not FFmpeg.");
            decoders = PortableAtracAudio.RunTool(path, ["-hide_banner", "-decoders"], timeout.Token).StandardOutput;
        }
        catch (OperationCanceledException ex) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        {
            throw new TimeoutException("FFmpeg did not respond to the executable check within 15 seconds.", ex);
        }
        foreach (string decoder in new[] { "atrac1", "atrac3plus", "dsd_lsbf_planar", "dsd_msbf" })
            if (!Regex.IsMatch(decoders, @"\b" + decoder + @"\b")) throw new NotSupportedException("FFmpeg lacks decoder: " + decoder);
        return version.Split('\n')[0].Trim();
    }
    internal static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(); }
    private static void NoLinks(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir is not null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("FFmpeg storage must not use a junction/symbolic link: " + dir.FullName);
    }
    private static void NoLinkedFile(string path)
    {
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Linked FFmpeg files are not supported: " + path);
    }
    private static void Activate(string root, FfmpegInstall info)
    {
        string temporary = Path.Combine(root, ".current-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(info));
            string pointer = Path.Combine(root, "current.json"); NoLinkedFile(pointer);
            if (File.Exists(pointer)) File.Replace(temporary, pointer, null); else File.Move(temporary, pointer);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static void CheckUrl(Uri uri)
    {
        if (uri.Scheme != "https" || uri.Host != "www.gyan.dev" || !uri.IsDefaultPort || !uri.AbsolutePath.StartsWith("/ffmpeg/builds/", StringComparison.Ordinal))
            throw new IOException("Unexpected download redirect; only official gyan.dev HTTPS downloads are accepted.");
    }
    private static async Task<HttpResponseMessage> OpenAsync(HttpClient client, Uri uri, CancellationToken token)
    {
        for (int hop = 0; hop < 6; hop++)
        {
            CheckUrl(uri);
            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                Uri? next = response.Headers.Location; response.Dispose();
                if (next is null) throw new IOException("Download redirect has no location.");
                uri = new Uri(uri, next); continue;
            }
            try { response.EnsureSuccessStatusCode(); return response; } catch { response.Dispose(); throw; }
        }
        throw new IOException("Too many download redirects.");
    }
    private static async Task DownloadAsync(HttpClient client, Uri uri, Stream destination, long limit, CancellationToken token, IProgress<string>? progress, IProgress<int>? percent = null)
    {
        using var response = await OpenAsync(client, uri, token);
        if (response.Content.Headers.ContentLength > limit) throw new IOException("Official package exceeds the download size limit.");
        await using var input = await response.Content.ReadAsStreamAsync(token);
        byte[] buffer = new byte[65536]; long total = 0, reported = -1; int count;
        while ((count = await input.ReadAsync(buffer, token)) > 0)
        {
            total += count; if (total > limit) throw new IOException("Download exceeds the size limit.");
            await destination.WriteAsync(buffer.AsMemory(0, count), token);
            if (total / (1024 * 1024) != reported) {
                reported = total / (1024 * 1024); progress?.Report($"Downloading / ダウンロード: {reported} MiB");
                if (response.Content.Headers.ContentLength is > 0) percent?.Report((int)Math.Clamp(total * 90L / response.Content.Headers.ContentLength.Value, 0, 90));
            }
        }
        if (total == 0 || (response.Content.Headers.ContentLength.HasValue && total != response.Content.Headers.ContentLength))
            throw new IOException("Incomplete download.");
    }
    public static async Task<string> DownloadLatestAsync(CancellationToken token, IProgress<string>? progress = null)
        => await InstallAsync(Root, token, progress);

    // Root/client injection is internal for isolated filesystem/network-failure tests; UI always uses official URLs and Root.
    internal static Task<string> InstallAsync(string root, CancellationToken token, IProgress<string>? progress = null, HttpClient? suppliedClient = null)
        => InstallCoreAsync(root, token, progress, suppliedClient, null);
    public static Task<string> DownloadLatestWithProgressAsync(CancellationToken token, IProgress<string> messages, IProgress<int> percent)
        => InstallCoreAsync(Root, token, messages, null, percent);
    internal static async Task<string> InstallCoreAsync(string root, CancellationToken token, IProgress<string>? progress, HttpClient? suppliedClient, IProgress<int>? percent)
    {
        await downloadGate.WaitAsync(token);
        string? staging = null;
        try
        {
            if (!Environment.Is64BitOperatingSystem) throw new NotSupportedException("The official gyan.dev package requires 64-bit Windows.");
            NoLinks(root);
            Directory.CreateDirectory(root);
            NoLinkedFile(Path.Combine(root, "download.lock"));
            using var processLock = new FileStream(Path.Combine(root, "download.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var previous = ReadInstall(root);
            using var ownClient = suppliedClient is null ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(20) } : null;
            HttpClient client = suppliedClient ?? ownClient!;
            progress?.Report("Checking official SHA-256 / 公式ハッシュ確認中");
            using var hashBytes = new MemoryStream();
            await DownloadAsync(client, new Uri(Site + Package + ".sha256"), hashBytes, 4096, token, null);
            string hashText = Encoding.UTF8.GetString(hashBytes.ToArray()).Trim();
            string hash = hashText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "";
            if (!IsHash(hash)) throw new InvalidDataException("Official SHA-256 response is invalid.");
            string versionDirectory = Path.Combine(root, hash);
            string executable = Path.Combine(versionDirectory, "ffmpeg.exe");
            NoLinks(versionDirectory); NoLinkedFile(executable);
            if (previous?.PackageHash == hash && File.Exists(executable) && Hash(executable) == previous.ExecutableHash)
            {
                ValidateExecutable(executable, token); progress?.Report("Already current; reusing downloaded FFmpeg / ダウンロード済みを再利用"); percent?.Report(100); return executable;
            }
            // Recover a fully verified version left behind if the app stopped before pointer commit.
            // Unknown/tampered directories are never overwritten or executed.
            if (Directory.Exists(versionDirectory))
            {
                string record = Path.Combine(versionDirectory, "download.json"); NoLinkedFile(record);
                if (!File.Exists(record) || new FileInfo(record).Length > 16384) throw new IOException("Unrecognized FFmpeg version directory; no files were replaced.");
                var saved = JsonSerializer.Deserialize<FfmpegInstall>(File.ReadAllText(record));
                if (saved is null || saved.Owner != Owner || saved.PackageHash != hash || !IsHash(saved.ExecutableHash) || !File.Exists(executable) || Hash(executable) != saved.ExecutableHash)
                    throw new InvalidDataException("Existing FFmpeg version failed integrity checks; no files were replaced.");
                ValidateExecutable(executable, token); token.ThrowIfCancellationRequested(); Activate(root, saved);
                progress?.Report("Recovered verified download / 検証済みFFmpegを再利用"); percent?.Report(100); return executable;
            }
            staging = Path.Combine(root, ".download-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(staging);
            string archive = Path.Combine(staging, "package.zip");
            await using (var output = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await DownloadAsync(client, new Uri(Site + Package), output, MaxDownload, token, progress, percent);
            token.ThrowIfCancellationRequested(); percent?.Report(95); progress?.Report("Verifying SHA-256 / ダウンロード検証中");
            if (Hash(archive) != hash) throw new InvalidDataException("FFmpeg SHA-256 mismatch. The old version has not been changed; retry after the vendor update finishes.");
            string unpacked = Path.Combine(staging, "verified"); Directory.CreateDirectory(unpacked);
            Extract(archive, unpacked, token);
            string version = ValidateExecutable(Path.Combine(unpacked, "ffmpeg.exe"), token);
            var info = new FfmpegInstall(Owner, hash, Hash(Path.Combine(unpacked, "ffmpeg.exe")), version, Site + Package);
            File.WriteAllText(Path.Combine(unpacked, "download.json"), JsonSerializer.Serialize(info));
            token.ThrowIfCancellationRequested();
            // Same-volume move + atomic pointer replacement. Readers keep the old version until commit.
            Directory.Move(unpacked, versionDirectory);
            Activate(root, info);
            progress?.Report("Ready / 利用可能: " + version + "\n" + executable);
            percent?.Report(100); return executable;
        }
        finally
        {
            try { if (staging is not null && Directory.Exists(staging)) Directory.Delete(staging, true); }
            catch (IOException ex) { progress?.Report("Temporary download cleanup failed: " + ex.Message); }
            catch (UnauthorizedAccessException ex) { progress?.Report("Temporary download cleanup failed: " + ex.Message); }
            finally { downloadGate.Release(); }
        }
    }
    internal static void Extract(string archive, string destination, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > 2000) throw new InvalidDataException("Too many archive entries.");
        long total = 0; var chosen = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName;
            if (name.Contains('\\') || name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(p => p is "." or "..") || !names.Add(name))
                throw new InvalidDataException("Unsafe/duplicate ZIP path.");
            if (((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Archive links are not accepted.");
            total = checked(total + entry.Length);
            if (entry.Length > 256L * 1024 * 1024 || total > MaxExpanded) throw new InvalidDataException("Archive expansion exceeds size limit.");
            string[] parts = name.Split('/');
            string? selected = parts.Length == 3 && parts[1] == "bin" && parts[2] == "ffmpeg.exe" ? "ffmpeg.exe" :
                parts.Length == 2 && (parts[1].Equals("LICENSE", StringComparison.OrdinalIgnoreCase) || parts[1].Equals("README.txt", StringComparison.OrdinalIgnoreCase)) ? parts[1] : null;
            if (selected is not null && !chosen.TryAdd(selected, entry)) throw new InvalidDataException("Ambiguous FFmpeg archive layout.");
        }
        if (!chosen.ContainsKey("ffmpeg.exe") || !chosen.ContainsKey("LICENSE") || !chosen.ContainsKey("README.txt")) throw new InvalidDataException("Archive lacks FFmpeg or license/readme files.");
        foreach (var pair in chosen)
        {
            using var input = pair.Value.Open(); using var output = new FileStream(Path.Combine(destination, pair.Key), FileMode.CreateNew);
            byte[] buffer = new byte[65536]; long size = 0; int count;
            while ((count = input.Read(buffer)) > 0) { token.ThrowIfCancellationRequested(); size += count; if (size > pair.Value.Length) throw new InvalidDataException("ZIP size mismatch."); output.Write(buffer, 0, count); }
            if (size != pair.Value.Length) throw new InvalidDataException("Incomplete archive entry.");
        }
    }
}

internal sealed class FfmpegMissingException : FileNotFoundException
{
    public FfmpegMissingException(string message, string? fileName = null) : base(message, fileName) { }
}
