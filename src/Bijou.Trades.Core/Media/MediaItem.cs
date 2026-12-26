namespace Bijou.Trades.Core.Media;

/// <summary>What an author says about a file. Stored next to it as YAML.</summary>
public sealed class MediaDetails
{
    /// <summary>Text for people and AI clients that can't see the image.</summary>
    public string Alt { get; set; } = "";

    /// <summary>Line shown under the image.</summary>
    public string Caption { get; set; } = "";

    /// <summary>Longer description, published under the image in both formats.</summary>
    public string Description { get; set; } = "";

    /// <summary>True when the image adds no information and needs no alt text.</summary>
    public bool Decorative { get; set; }
}

/// <summary>A file in the media library.</summary>
public sealed record MediaItem(string Path, long Size, string Version, int Width, int Height, MediaDetails Details)
{
    private static readonly int[] Widths = [480, 960, 1600];

    /// <summary>Public path.</summary>
    public string Url => "/media/" + Path;

    /// <summary>Public path that changes with the file, so it can be cached for a year.</summary>
    public string VersionedUrl => $"{Url}?v={Version}";

    /// <summary>True when resized copies exist.</summary>
    public bool Resizable => Width > 0 && !Path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>Widths of the WebP copies.</summary>
    public IEnumerable<int> VariantWidths =>
        Resizable ? Widths.Where(w => w < Width).Append(Math.Min(Width, Widths[^1])).Distinct() : [];

    /// <summary>File name of a WebP copy.</summary>
    public static string VariantPath(string path, int width) => $"{path}.{width}.webp";

    /// <summary>Public path of a WebP copy.</summary>
    public string VariantUrl(int width) => $"/media/{VariantPath(Path, width)}?v={Version}";
}
