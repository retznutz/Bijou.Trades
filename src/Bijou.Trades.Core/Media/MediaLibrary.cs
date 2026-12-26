using System.Collections.Concurrent;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Storage;
using NetVips;

namespace Bijou.Trades.Core.Media;

/// <summary>Reads, checks and prepares media files.</summary>
public sealed class MediaLibrary(CmsPaths paths)
{
    /// <summary>Largest accepted upload.</summary>
    public const long MaxBytes = 25 * 1024 * 1024;

    private const long MaxPixels = 100_000_000;

    /// <summary>File types that are accepted and served.</summary>
    public static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".pdf"] = "application/pdf"
    };

    private readonly ConcurrentDictionary<string, (int Width, int Height)> _sizes = new();

    /// <summary>Lists every usable file with its details.</summary>
    public Dictionary<string, MediaItem> Load(List<string> problems)
    {
        var items = new Dictionary<string, MediaItem>(StringComparer.Ordinal);
        foreach (var file in new DirectoryInfo(paths.Media).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(paths.Media, file.FullName).Replace('\\', '/');
            if (!ContentTypes.ContainsKey(file.Extension.ToLowerInvariant()) || path.Split('/').Any(s => s.StartsWith('.')))
            {
                continue;
            }

            try
            {
                var version = Page.HashOf(BitConverter.GetBytes(file.LastWriteTimeUtc.Ticks ^ (file.Length << 20)))[..10];
                var (width, height) = file.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? (0, 0)
                    : _sizes.GetOrAdd($"{path}|{version}", _ => Measure(file.FullName));
                var details = File.Exists(file.FullName + ".yml")
                    ? Yaml.Read<MediaDetails>(File.ReadAllText(file.FullName + ".yml"))
                    : new MediaDetails();
                items[path] = new MediaItem(path, file.Length, version, width, height, details);
            }
            catch (Exception e) when (e is VipsException or CmsException or IOException or YamlDotNet.Core.YamlException)
            {
                problems.Add($"media/{path}: {FirstLine(e)}");
            }
        }

        return items;
    }

    /// <summary>Checks an upload by its bytes, not its name, and stores it. Returns its path.</summary>
    public string Store(byte[] bytes, string fileName)
    {
        if (bytes.LongLength > MaxBytes)
        {
            throw new CmsException(CmsError.Invalid, "Files can be up to 25 MB.");
        }

        var extension = Sniff(bytes)
            ?? throw new CmsException(CmsError.Invalid, "Only JPG, PNG, WebP, GIF and PDF files can be uploaded.");
        var name = SafePath.Slugify(Path.GetFileNameWithoutExtension(fileName));
        name = name.Length == 0 ? "file" : name[..Math.Min(name.Length, 80)].Trim('-');
        var folder = DateTime.UtcNow.ToString("yyyy");
        var path = $"{folder}/{name}{extension}";
        for (var n = 2; File.Exists(SafePath.Resolve(paths.Media, path)); n++)
        {
            path = $"{folder}/{name}-{n}{extension}";
        }

        var full = SafePath.Resolve(paths.Media, path);
        AtomicFile.Write(full, bytes);
        try
        {
            if (extension != ".pdf")
            {
                Measure(full);
            }
        }
        catch (Exception e) when (e is VipsException or CmsException)
        {
            File.Delete(full);
            throw e as CmsException ?? new CmsException(CmsError.Invalid, "That image is damaged and can't be read.");
        }

        return path;
    }

    /// <summary>Creates web-ready copies that are missing. Location and camera data never reach them.</summary>
    public void Prepare(MediaItem item)
    {
        var source = SafePath.Resolve(paths.Media, item.Path);
        var target = SafePath.Resolve(paths.OutputMedia, item.Path);
        var marker = target + ".v";
        if (File.Exists(marker) && File.ReadAllText(marker) == item.Version)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (!item.Resizable)
        {
            File.Copy(source, target, overwrite: true);
        }
        else
        {
            using (var image = Image.NewFromFile(source).Autorot())
            {
                Replace(target, temp => Save(image, temp, Path.GetExtension(target).ToLowerInvariant()));
            }

            foreach (var width in item.VariantWidths)
            {
                using var small = Image.Thumbnail(source, width, height: 10_000_000, size: Enums.Size.Down);
                Replace(SafePath.Resolve(paths.OutputMedia, MediaItem.VariantPath(item.Path, width)),
                    temp => small.Webpsave(temp, q: 80, keep: Enums.ForeignKeep.Icc));
            }
        }

        AtomicFile.Write(marker, item.Version);
    }

    /// <summary>Deletes web-ready copies whose source is gone.</summary>
    public void RemoveStale(IReadOnlyDictionary<string, MediaItem> items)
    {
        if (!Directory.Exists(paths.OutputMedia))
        {
            return;
        }

        var wanted = items.Values
            .SelectMany(i => i.VariantWidths.Select(w => MediaItem.VariantPath(i.Path, w)).Append(i.Path).Append(i.Path + ".v"))
            .ToHashSet();
        foreach (var file in Directory.EnumerateFiles(paths.OutputMedia, "*", SearchOption.AllDirectories))
        {
            if (!wanted.Contains(Path.GetRelativePath(paths.OutputMedia, file).Replace('\\', '/')))
            {
                File.Delete(file);
            }
        }
    }

    private static void Save(Image image, string path, string extension)
    {
        switch (extension)
        {
            case ".png": image.Pngsave(path, compression: 9, keep: Enums.ForeignKeep.Icc); break;
            case ".webp": image.Webpsave(path, q: 90, keep: Enums.ForeignKeep.Icc); break;
            default: image.Jpegsave(path, q: 88, optimizeCoding: true, interlace: true, keep: Enums.ForeignKeep.Icc); break;
        }
    }

    private static void Replace(string path, Action<string> write)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            write(temp);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    // Only the header is read here, so an image that would unpack to gigabytes is refused before decoding.
    private static (int Width, int Height) Measure(string path)
    {
        using var image = Image.NewFromFile(path);
        if ((long)image.Width * image.Height > MaxPixels)
        {
            throw new CmsException(CmsError.Invalid, "That image is too large. The limit is 100 megapixels.");
        }

        var sideways = image.Contains("orientation") && image.Get("orientation") is int and >= 5 and <= 8;
        return sideways ? (image.Height, image.Width) : (image.Width, image.Height);
    }

    private static string? Sniff(ReadOnlySpan<byte> b) => b switch
    {
        [0xFF, 0xD8, 0xFF, ..] => ".jpg",
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => ".png",
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', ..] => ".gif",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => ".webp",
        [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', ..] => ".pdf",
        _ => null
    };

    private static string FirstLine(Exception e) => e.Message.Split('\n')[0];
}
