namespace Bijou.Trades.Core.Content;

/// <summary>Settings from site.yml.</summary>
public sealed class SiteConfig
{
    /// <summary>Site name.</summary>
    public string Name { get; set; } = "My site";

    /// <summary>One or two sentences on what the site is. Opens llms.txt.</summary>
    public string Description { get; set; } = "";

    /// <summary>Public address without a trailing slash.</summary>
    public string BaseUrl { get; set; } = "http://localhost:5080";

    /// <summary>Language code of the content.</summary>
    public string Language { get; set; } = "en";

    /// <summary>Main navigation.</summary>
    public List<MenuItem> Menu { get; set; } = [];

    /// <summary>How AI clients are treated.</summary>
    public AiSettings Ai { get; set; } = new();

    /// <summary>Old URL to new URL.</summary>
    public Dictionary<string, string> Redirects { get; set; } = [];

    /// <summary>Short names for addresses outside the site, so they are written once and changed in one place.</summary>
    public Dictionary<string, string> Links { get; set; } = [];

    /// <summary>Turns "shop:/cart" into the address named shop plus /cart. Anything else is returned as written.</summary>
    public string Expand(string url)
    {
        var colon = url.IndexOf(':');
        if (colon < 1 || Links.GetValueOrDefault(url[..colon]) is not { Length: > 0 } address)
        {
            return url;
        }

        var rest = url[(colon + 1)..];
        return rest.Length == 0 ? address : address.TrimEnd('/') + (rest[0] is '/' or '?' or '#' ? "" : "/") + rest;
    }
}

/// <summary>A navigation link.</summary>
public sealed class MenuItem
{
    /// <summary>Link text.</summary>
    public string Label { get; set; } = "";

    /// <summary>Site path or full address.</summary>
    public string Url { get; set; } = "";
}

/// <summary>How AI clients are treated.</summary>
public sealed class AiSettings
{
    /// <summary>Send Markdown to known AI bots at a page's normal URL, even when they don't ask.</summary>
    public bool ServeMarkdownToBots { get; set; } = true;

    /// <summary>User agent fragments treated as AI bots.</summary>
    public List<string> Bots { get; set; } =
    [
        "GPTBot", "OAI-SearchBot", "ChatGPT-User", "ClaudeBot", "Claude-User", "Claude-SearchBot",
        "PerplexityBot", "Perplexity-User", "MistralAI-User", "DuckAssistBot", "meta-externalagent", "CCBot"
    ];

    /// <summary>Bots told to stay away in robots.txt.</summary>
    public List<string> Blocked { get; set; } = [];
}
