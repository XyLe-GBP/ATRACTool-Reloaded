using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.IO;

namespace ATRACTool_Reloaded;

internal static class PlaylistArtwork
{
    private const int MaxTagBytes = 32 * 1024 * 1024, MaxImageBytes = 16 * 1024 * 1024;

    // Embedded data only. Never open a picture URL, sidecar file, or write metadata to the source.
    public static Bitmap? Load(string path, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            string extension = Path.GetExtension(path).ToLowerInvariant();
            TagLib.IPicture[] pictures;
            if (extension is ".oma" or ".dff") pictures = ReadContainerPictures(path, extension, token);
            else if (extension is ".flac" or ".wav" or ".dsf")
            {
                using var file = TagLib.File.Create(path, TagLib.ReadStyle.None);
                pictures = file.Tag.Pictures;
            }
            else return null; // AEA has no standard embedded-picture field.

            foreach (var picture in pictures.OrderBy(p => p.Type == TagLib.PictureType.FrontCover ? 0 : 1))
            {
                token.ThrowIfCancellationRequested();
                if (picture.MimeType == "-->" || picture.Data.Count == 0 || picture.Data.Count > MaxImageBytes) continue;
                try
                {
                    using var bytes = new MemoryStream(picture.Data.Data, writable: false);
                    using var decoded = Image.FromStream(bytes, useEmbeddedColorManagement: false, validateImageData: true);
                    if ((long)decoded.Width * decoded.Height > 32_000_000) continue;
                    double scale = Math.Min(1, 768.0 / Math.Max(decoded.Width, decoded.Height));
                    var image = new Bitmap(Math.Max(1, (int)(decoded.Width * scale)), Math.Max(1, (int)(decoded.Height * scale)));
                    try
                    {
                        using (var graphics = Graphics.FromImage(image))
                        {
                            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            graphics.DrawImage(decoded, new Rectangle(0, 0, image.Width, image.Height));
                        }
                        token.ThrowIfCancellationRequested();
                        return image; // Independent bitmap: no source stream or tag file remains open.
                    }
                    catch { image.Dispose(); throw; }
                }
                catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
                { FormMain.DebugWarn("[PlaylistArtwork] Unreadable embedded picture: " + ex.Message); }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { FormMain.DebugWarn($"[PlaylistArtwork] {path}: {ex.Message}"); }
        return null;
    }

    private static TagLib.IPicture[] ReadContainerPictures(string path, string extension, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        if (extension == ".oma") return ReadId3(stream, stream.Length);
        Span<byte> header = stackalloc byte[16]; stream.ReadExactly(header);
        if (!header[..4].SequenceEqual("FRM8"u8) || !header[12..].SequenceEqual("DSD "u8)) return [];
        ulong size = BinaryPrimitives.ReadUInt64BigEndian(header[4..12]);
        if (size < 4 || size > (ulong)stream.Length - 12) return [];
        long end = 12 + (long)size;
        Span<byte> chunk = stackalloc byte[12];
        while (stream.Position <= end - 12)
        {
            token.ThrowIfCancellationRequested(); stream.ReadExactly(chunk);
            ulong length = BinaryPrimitives.ReadUInt64BigEndian(chunk[4..]);
            if (length > (ulong)(end - stream.Position)) return [];
            if (chunk[..4].SequenceEqual("ID3 "u8) || chunk[..4].SequenceEqual("id3 "u8)) return ReadId3(stream, (long)length);
            stream.Position += (long)length + (long)(length & 1);
        }
        return [];
    }

    private static TagLib.IPicture[] ReadId3(Stream stream, long available)
    {
        if (available < 10) return [];
        byte[] header = new byte[10]; stream.ReadExactly(header);
        if (!header.AsSpan(0, 3).SequenceEqual("ID3"u8) && !header.AsSpan(0, 3).SequenceEqual("ea3"u8)) return [];
        if (header.AsSpan(6, 4).ToArray().Any(b => b >= 128)) return [];
        int size = (header[6] << 21) | (header[7] << 14) | (header[8] << 7) | header[9];
        if (size > MaxTagBytes || size > available - 10) return [];
        byte[] tag = new byte[10 + size]; header.CopyTo(tag, 0);
        "ID3"u8.CopyTo(tag); // Sony's ea3 metadata uses the ID3v2 frame layout.
        stream.ReadExactly(tag.AsSpan(10));
        return new TagLib.Id3v2.Tag(new TagLib.ByteVector(tag)).Pictures;
    }
}
