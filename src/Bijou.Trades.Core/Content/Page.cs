using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Bijou.Trades.Core.Content;

/// <summary>One Markdown source file.</summary>
public sealed class Page
{
    /// <summary>Path under the content folder without extension.</summary>
    public required string Id { get; init; }

    /// <summary>Front matter exactly as written.</summary>
    public required string FrontMatter { get; init; }

    /// <summary>Markdown body.</summary>
    public required string Body { get; init; }

    /// <summary>Front matter as plain values.</summary>
    public required Dictionary<string, object?> Fields { get; init; }

    /// <summary>Hash of the file, used to notice edits made by someone else.</summary>
    public required string Hash { get; init; }

    /// <summary>Public path. An index file takes its folder's path.</summary>
    public string Url => UrlOf(Id);

    /// <summary>Public path of the Markdown version.</summary>
    public string MarkdownUrl => MarkdownUrlOf(Url);

    /// <summary>Content type name.</summary>
    public string Type => Text("type") is { Length: > 0 } type ? type : "page";

    /// <summary>Page title.</summary>
    public string Title => Text("title") is { Length: > 0 } title ? title : Id;

    /// <summary>Short summary.</summary>
    public string Description => Text("description");

    /// <summary>Whether the page is kept off the public site.</summary>
    public bool Draft => Fields.GetValueOrDefault("draft") is true;

    /// <summary>Publication date as written.</summary>
    public string Date => Text("date");

    /// <summary>Last change, falling back to the publication date.</summary>
    public string Updated => Text("updated") is { Length: > 0 } updated ? updated : Date;

    /// <summary>Tags.</summary>
    public IEnumerable<string> Tags => Fields.GetValueOrDefault("tags") is List<object?> tags ? tags.Select(AsText) : [];

    /// <summary>Reads a front matter value as text.</summary>
    public string Text(string key) => AsText(Fields.GetValueOrDefault(key));

    /// <summary>Formats a plain value the way it was written.</summary>
    public static string AsText(object? value) => value switch
    {
        null => "",
        bool flag => flag ? "true" : "false",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    /// <summary>Public path for a page id.</summary>
    public static string UrlOf(string id)
    {
        var lower = id.ToLowerInvariant();
        return lower == "index" ? "/" : "/" + (lower.EndsWith("/index") ? lower[..^6] : lower);
    }

    /// <summary>Markdown path for a public path.</summary>
    public static string MarkdownUrlOf(string url) => url == "/" ? "/index.md" : url + ".md";

    /// <summary>Short content hash.</summary>
    public static string HashOf(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..32];

    /// <summary>Reads a source file.</summary>
    public static Page Parse(string id, byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Replace("\r\n", "\n");
        var (front, body) = ("", text);
        if (text.StartsWith("---\n"))
        {
            // Searching from the first line's newline also finds an empty front matter block.
            var end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
            if (end >= 0)
            {
                front = end < 4 ? "" : text[4..(end + 1)];
                body = text[(end + 5)..];
            }
            else if (text.EndsWith("\n---"))
            {
                front = text.Length > 8 ? text[4..^3] : "";
                body = "";
            }
        }

        return new Page { Id = id, FrontMatter = front, Body = body, Fields = Yaml.ReadMap(front), Hash = HashOf(bytes) };
    }

    /// <summary>Produces the source file text with changed values, leaving everything else as it was.</summary>
    public string With(IReadOnlyDictionary<string, object?> updates, string? body)
    {
        var content = body is null || body == Body.TrimStart('\n') ? Body : "\n" + body.Trim('\n') + "\n";
        return $"---\n{Yaml.Patch(FrontMatter, updates)}---\n{content}";
    }
}
