using System.Globalization;
using Bijou.Trades.Core.Content;

namespace Bijou.Trades.Core.Delivery;

/// <summary>Decides whether a request for a page gets its HTML or its Markdown file.</summary>
public static class FormatNegotiator
{
    // Search engines index the HTML. Sending them anything else risks being treated as cloaking, so this isn't a setting.
    private static readonly string[] SearchEngines =
    [
        "Googlebot", "Google-InspectionTool", "Storebot-Google", "AdsBot-Google", "GoogleOther", "bingbot", "BingPreview",
        "DuckDuckBot", "Applebot", "YandexBot", "Baiduspider", "Slurp"
    ];

    /// <summary>True when the Markdown file should be sent.</summary>
    public static bool WantsMarkdown(string? accept, string? userAgent, AiSettings settings)
    {
        var agent = userAgent ?? "";
        if (SearchEngines.Any(s => agent.Contains(s, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return PrefersMarkdown(accept)
            || (settings.ServeMarkdownToBots
                && settings.Bots.Any(b => b.Length > 2 && agent.Contains(b, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// True when text/markdown is named and ranks above HTML. At equal rank the one listed first wins, because agents
    /// send "text/markdown, text/html" without weights.
    /// </summary>
    public static bool PrefersMarkdown(string? accept)
    {
        if (string.IsNullOrEmpty(accept) || !accept.Contains("markdown", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        (double Quality, int Order)? markdown = null, html = null, textAny = null, any = null;
        var order = 0;
        foreach (var part in accept.Split(','))
        {
            var pieces = part.Split(';', StringSplitOptions.TrimEntries);
            var quality = 1.0;
            foreach (var parameter in pieces.Skip(1))
            {
                if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                    && !double.TryParse(parameter.AsSpan(2), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out quality))
                {
                    quality = 0;
                }
            }

            var entry = (quality, order++);
            switch (pieces[0].Trim().ToLowerInvariant())
            {
                case "text/markdown": markdown ??= entry; break;
                case "text/html": html ??= entry; break;
                case "text/*": textAny ??= entry; break;
                case "*/*": any ??= entry; break;
            }
        }

        if (markdown is not { Quality: > 0 } wanted)
        {
            return false;
        }

        if (html is { } named)
        {
            return wanted.Quality > named.Quality || (wanted.Quality == named.Quality && wanted.Order < named.Order);
        }

        return wanted.Quality >= ((textAny ?? any)?.Quality ?? 0);
    }
}
