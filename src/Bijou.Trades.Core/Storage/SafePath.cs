using System.Text.RegularExpressions;

namespace Bijou.Trades.Core.Storage;

/// <summary>The only way names from users, uploads or URLs become file paths.</summary>
public static partial class SafePath
{
    private static readonly string[] ReservedRoots = ["_cms", "media", "assets"];

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]*(/[a-z0-9][a-z0-9_-]*)*$")]
    private static partial Regex PageIdPattern();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();

    /// <summary>Resolves a relative path under a root, refusing anything that could leave it or reach a hidden file.</summary>
    public static string Resolve(string root, string relative)
    {
        var bad = string.IsNullOrWhiteSpace(relative)
            || relative.Length > 400
            || relative.Contains('\\')
            || relative.Contains(':')
            || relative.Any(char.IsControl)
            || relative.Split('/').Any(s => s.Length == 0 || s.StartsWith('.') || s.EndsWith('.') || s.EndsWith(' '));
        if (bad)
        {
            throw new CmsException(CmsError.Invalid, "That path is not allowed.");
        }

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var full = Path.GetFullPath(Path.Combine(fullRoot, relative));
        return full.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? full
            : throw new CmsException(CmsError.Invalid, "That path is not allowed.");
    }

    /// <summary>True when an id is a lowercase slug path outside the reserved prefixes.</summary>
    public static bool IsPageId(string? id) =>
        id is { Length: > 0 and <= 200 } && PageIdPattern().IsMatch(id) && !ReservedRoots.Contains(id.Split('/')[0]);

    /// <summary>Turns any text into a lowercase slug.</summary>
    public static string Slugify(string text)
    {
        var plain = string.Concat(text.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark));
        return NotSlug().Replace(plain.ToLowerInvariant(), "-").Trim('-');
    }
}
